---
name: continuous-delivery
description: Contract of the continuous delivery cycle of the ms2-plans-and-recipes-catalog microservice (GitHub Actions Release, GHCR, SSH deploy to the VM, Caddy and Dozzle). Use it ALWAYS before touching .github/workflows/cd.yml, deploy/prod-compose.yml, deploy/deploy.sh, deploy/Caddyfile or the SSH secrets, when a Release run fails, or when the VM has to be updated or diagnosed. Language: EN.
---

# Continuous delivery — ms2-plans-and-recipes-catalog

This cycle is already built and has run in production. Do not redesign it: adjust it inside
these rules.

## Pieces

| Piece | Path | Role |
|---|---|---|
| Release pipeline | `.github/workflows/cd.yml` | Jobs `build` (images) and `release` (SSH deploy). |
| Production stack | `deploy/prod-compose.yml` | postgres, rabbitmq, migrate, api, worker, dozzle, caddy. |
| Deploy script | `deploy/deploy.sh` | Runs in the VM: login, pull, topology, migrate, up, health, rollback. |
| HTTPS | `deploy/Caddyfile` | sslip.io name of the IP → API and Dozzle, Let's Encrypt certificates. |
| Images | `ghcr.io/nur-tricenter/ms2-catalog-api`, `.../ms2-catalog-worker` | `sha-xxxxxxx` and `latest`. |
| Documentation | `docs/CONTINUOUS_DELIVERY.md` | The full cycle, the VM setup and the troubleshooting table. |

## Cycle

```
push to main  ->  cd.yml build     ->  restore, lint, build, tests
                                     -> docker build (API, worker) with the NuGet build secrets
                                     -> push to GHCR: sha-xxxxxxx and latest
              ->  cd.yml release   ->  scp prod-compose.yml, deploy.sh, Caddyfile to /opt/ms2
                                     ->  ssh vm "REGISTRY_USER=<actor> /opt/ms2/deploy.sh sha-xxxxxxx"
                                           deploy.sh: docker login ghcr.io (token on stdin)
                                                      pull api worker
                                                      up -d postgres rabbitmq
                                                      declare ms2.user-published (exchange, queue, binding)
                                                      run --rm migrate (NEW image; aborts if it fails)
                                                      up -d --remove-orphans
                                                      wait /health -> .current-tag -> prune
                                                      on failure: back to the previous tag, exit 1
                                     ->  curl http://<IP>:8080/health from outside
                                     ->  summary: ps, stats, api and worker logs
```

## Hard rules

1. `main` is the only branch that triggers the Release. Never add `develop` to `cd.yml` (the
   Release deploys; `develop` is integration).
2. The tag is the short commit sha. Never deploy `latest`: the rollback depends on exact tags.
3. `migrate` runs with the NEW image BEFORE `up -d`, and its failure aborts without touching the
   running version.
4. The worker consumes `ms2.user-published`, which the platform declares in the orchestrator's
   `rabbitmq-definitions.json`. This standalone broker starts empty, so `deploy.sh` declares the
   exchange, the queue and the binding every release (idempotent).
5. `migrate` builds the full host: it needs the JWT and RabbitMQ environment, like the API.
6. The SSH key never goes in the repository: only in the GitHub secrets (`SSH_PRIVATE_KEY` or,
   preferred, `SSH_PRIVATE_KEY_B64`).
7. Never commit values of `/opt/ms2/.env` (the Postgres password and the Dozzle login).
8. The API's `Migrations__ApplyOnStartup` stays `false` in production; only the `migrate` service
   changes the schema.

## Commands

```bash
# The same build the pipeline runs, locally
dotnet restore ms2-plans-and-recipes-catalog.slnx
dotnet format whitespace ms2-plans-and-recipes-catalog.slnx --verify-no-changes
dotnet build ms2-plans-and-recipes-catalog.slnx -c Release --no-restore
dotnet test Test/Test.csproj -c Release --no-build

# Validate the production stack without a daemon
POSTGRES_PASSWORD=x MS2_TAG=sha-test123 docker compose -f deploy/prod-compose.yml config --quiet

# In the VM (ssh deploy@<IP>)
cd /opt/ms2
cat .current-tag
MS2_TAG=$(cat .current-tag) docker compose -f prod-compose.yml ps
MS2_TAG=$(cat .current-tag) docker compose -f prod-compose.yml logs --tail 50 api worker caddy
cat .dozzle-password    # Dozzle login (user admin)

# Re-deploy a previous version
/opt/ms2/deploy.sh sha-<previous>
```

## Common failures

| Symptom | Cause | Fix |
|---|---|---|
| `Load key ... error in libcrypto` | Corrupted key secret | Set `SSH_PRIVATE_KEY_B64` (base64 of the file) |
| `Permission denied (publickey)` | Public key missing in the VM, or wrong `SSH_USER` | Check `/home/deploy/.ssh/authorized_keys` |
| `Jwt:SecretKey has no value` | `migrate` without JWT env | Add the `Jwt__*` variables to the `migrate` service |
| Worker restart-loop, `no queue 'ms2.user-published'` | Empty broker | `deploy.sh` declares the topology; re-run the Release |
| `denied` pulling from GHCR | Package not linked to the repo | Packages settings → link the repository |
