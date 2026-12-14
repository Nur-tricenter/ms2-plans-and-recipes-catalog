# CI/CD — MS2

The full cycle of this service: hooks before the commit, CI on every pull request with
analysis and coverage in SonarCloud, and a release to a cloud VM on every push to `main`,
calling a script on the machine over SSH. After the release, the server stays monitored
with Dozzle and served over HTTPS by Caddy.

```
git commit
   └─ .husky/pre-commit ── lint-staged (dotnet format on the staged .cs) → unit tests

pull request to main or develop (open, update or review requested)
   └─ CI (ci.yml)
        ├─ build-and-test ── restore → lint → build → tests
        └─ sonarcloud ────── static analysis + coverage (OpenCover) in SonarCloud

merge to main (push to main)
   └─ Release (cd.yml)
        ├─ build ──── dotnet build → dotnet test → API and worker images to GHCR (sha-xxxxxxx and latest)
        └─ release ── scp of prod-compose.yml, deploy.sh and Caddyfile to /opt/ms2
                      ssh vm "/opt/ms2/deploy.sh sha-xxxxxxx"
                            ├─ docker login ghcr.io (short-lived job token)
                            ├─ pull api and worker
                            ├─ postgres and rabbitmq up; declare the consumer queue ms2.user-published
                            ├─ run the migrate one-shot with the NEW image (aborts if it fails)
                            ├─ docker compose up -d
                            ├─ wait for /health
                            └─ if it fails: back to the previous tag and the job goes red
                      curl http://<IP>:8080/health from outside
                      run summary: containers, resources and the latest logs

production
   ├─ Caddy on https://<ip-with-dashes>.sslip.io ── the API (Let's Encrypt certificate)
   ├─ Caddy on https://logs.<ip-with-dashes>.sslip.io ── Dozzle: live logs, CPU and memory
   └─ the summary of every Release run: containers, stats and logs
```

## Final project requirements and where they are met

| Requirement | Where |
|---|---|
| Pre-commit that formats the code | `.husky/pre-commit` → `lint-staged.config.js` → `dotnet format whitespace` on the staged `.cs` |
| Pre-commit that runs the unit tests | `.husky/pre-commit` → `dotnet test Test/Test.csproj --filter "FullyQualifiedName!~Catalog.Tests.IntegrationTest"` |
| CI: source compilation | `ci.yml`, job `build-and-test` |
| CI: SonarCloud analysis | `ci.yml`, job `sonarcloud` |
| CI: coverage report in SonarCloud | `ci.yml`, job `sonarcloud` (OpenCover) |
| Build only on PR or review request | `ci.yml`: `pull_request` with `opened`, `synchronize`, `reopened`, `ready_for_review`, `review_requested` |
| Release with 2 jobs: build and release | `cd.yml`: job `build` (compiles, tests, publishes images) and job `release` (SSH deploy) |
| Release only on push to main | `cd.yml`: `on: push: branches: [main]` |
| Release on a VM over SSH and Docker | `deploy/deploy.sh` called over SSH; the stack is `deploy/prod-compose.yml` |
| Monitoring after the release | Dozzle at `https://logs.<domain>` (and `:9999`), plus the run summary |
| `main` and `develop` blocked for direct commits | The repository ruleset (`ramas-principales`) |

## Pieces

| File | What it does |
|---|---|
| `.husky/pre-commit`, `lint-staged.config.js` | Commit gate: format and unit tests. `pnpm install` activates it |
| `.github/workflows/ci.yml` | CI on pull requests (and on demand) |
| `.github/workflows/cd.yml` | Release on every push to `main`, or on demand |
| `src/Catalog.App/Dockerfile`, `src/Catalog.WorkerService/Dockerfile` | Multi-stage images of the API and the worker |
| `deploy/prod-compose.yml` | The VM stack: postgres, rabbitmq, migrate, api, worker, dozzle and caddy |
| `deploy/deploy.sh` | The script the VM runs: pull, topology, migrate, up, health check, rollback |
| `deploy/Caddyfile` | HTTPS: the sslip.io name of the IP for the API and for Dozzle |

The images live in `ghcr.io/nur-tricenter/ms2-catalog-api` and
`ghcr.io/nur-tricenter/ms2-catalog-worker`. The release job uses the workflow's own
`GITHUB_TOKEN` to publish and to pull, so no Docker Hub account and no stored token in the
VM are needed.

## Secrets

| Secret | Why |
|---|---|
| `SSH_HOST` | The VM's public IP |
| `SSH_USER` | `deploy` |
| `SSH_PRIVATE_KEY` | The private key that GitHub Actions uses (its public half is in the VM's `authorized_keys`) |
| `SSH_PRIVATE_KEY_B64` | Optional and recommended: the same key in base64 (one line, impossible to corrupt while pasting). It wins over `SSH_PRIVATE_KEY` when present |
| `SSH_PORT` | Optional; `22` by default |
| `NUGET_USERNAME`, `NUGET_TOKEN` | The private GitHub Packages feed the build restores from |

## The VM (DigitalOcean or any Ubuntu host)

- Ubuntu 24.04, **2 GB of RAM minimum**, a public IP.
- Docker Engine and the compose plugin; the user `deploy` in the `docker` group.
- `/opt/ms2/` with a `.env` holding `POSTGRES_PASSWORD` and `dozzle/users.yml` for the
  Dozzle login.
- Firewall: only **22**, **8080** and **9999** (or 80/443 if you front it with Caddy).

The base setup is the one in `Actividades y Presentacion final/Actividad-3` of the workspace
documentation.

## Daily use

```
branch → PR (CI runs) → review and merge → Release → the VM is updated, no manual steps
```

Every release uses the exact commit's image (`sha-xxxxxxx`), so an older version can be
restarted in the VM with:

```bash
/opt/ms2/deploy.sh sha-<previous commit>
```

## Monitoring

- **Dozzle**: `https://logs.<ip-with-dashes>.sslip.io` (or `http://<IP>:9999`), user `admin`
  and the password in `/opt/ms2/.dozzle-password`. Live logs of every container with search,
  plus CPU and memory.
- **Run summary**: after every Release, the containers' status and the last logs of the API
  and the worker.
- **In the VM**:
  ```bash
  cd /opt/ms2
  cat .current-tag
  MS2_TAG=$(cat .current-tag) docker compose -f prod-compose.yml ps
  MS2_TAG=$(cat .current-tag) docker compose -f prod-compose.yml logs --tail 50 api
  ```

## If something fails

| Symptom in the job | Likely cause |
|---|---|
| `Load key ...: error in libcrypto` | The SSH key secret was pasted corrupted. Set `SSH_PRIVATE_KEY_B64` (base64 of the file) |
| `Permission denied (publickey)` | The public key is not in the VM's `authorized_keys`, or `SSH_USER` is not `deploy` |
| `ssh: connect ... timed out` | The VM is off, or port 22 is closed |
| `denied` when pulling from GHCR | The package is not linked to the repository (Packages settings) |
| `Jwt:SecretKey has no value` in the migrate step | The `migrate` service is missing its JWT environment |
| The worker restart-loops with `NOT_FOUND - no queue 'ms2.user-published'` | The broker was empty: `deploy.sh` declares the queue, exchange and binding on every release |
| `deploy.sh` says the API did not answer | Read the logs it prints. The script already went back to the previous version |

## Video script (1–2 minutes)

1. **(15 s)** The repository: `.husky/pre-commit`, `ci.yml` and `cd.yml`. A small commit shows the hook running.
2. **(20 s)** A PR: CI green (build, tests, SonarCloud with coverage). A direct push to `main` is rejected.
3. **(30 s)** Merge: Release runs. Open the `Run deploy.sh in the VM` step (`pull`, `migrate`, `MS2 sha-… responde`) and the run summary.
4. **(20 s)** Browser: `https://<ip-with-dashes>.sslip.io/swagger` with the change, and Dozzle at `https://logs.<ip-with-dashes>.sslip.io` with live logs and CPU/memory.
5. **(5 s)** Closing: "Hooks, CI with SonarCloud, Docker images, release over SSH and monitoring."
