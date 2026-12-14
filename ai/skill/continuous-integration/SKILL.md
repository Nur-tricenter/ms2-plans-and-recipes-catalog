---
name: continuous-integration
description: Contract of the continuous integration cycle of the ms2-plans-and-recipes-catalog microservice (Husky, lint-staged, GitHub Actions and SonarCloud). Use it ALWAYS before touching the git hooks, lint-staged.config.js, .github/workflows/ci.yml, Directory.Build.props or the Sonar configuration, when a commit is rejected by a hook, or when a pipeline job fails. Language: EN.
---

# Continuous integration — ms2-plans-and-recipes-catalog

This cycle is already built. Do not redesign it: adjust it inside these rules.

## Pieces

| Piece | Path | Role |
|---|---|---|
| Husky | `.husky/pre-commit` | Versioned git hook. `pnpm install` activates it (the `prepare` script). |
| lint-staged | `lint-staged.config.js` | Runs the linter only on the files in the commit. |
| Linter / formatter | `dotnet format whitespace` + `.editorconfig` | `.cs` with **4 spaces**; YAML, JSON, XML and project files with 2 spaces. |
| Analyzer | `SonarAnalyzer.CSharp` in `Directory.Build.props` | The Sonar rules on every build, as warnings. |
| Pipeline | `.github/workflows/ci.yml` | Jobs `build-and-test` and `sonarcloud`. |
| Local cycle | `scripts/ci-local.sh` | The same steps as `build-and-test`, runnable offline. |
| Automatic install | Target `InstalarHooksGit` in `Directory.Build.props` | Runs `pnpm install` on the first local build if `node_modules` is missing. It does not run with `CI=true` nor with `HUSKY=0`. |

## Cycle

```
git commit  ->  .husky/pre-commit  ->  lint-staged  ->  dotnet format whitespace --verify-no-changes --include <the .cs in the commit>
                                   ->  dotnet test Test/Test.csproj --filter "FullyQualifiedName!~Catalog.Tests.IntegrationTest"
push / PR   ->  ci.yml             ->  restore, format check, build, tests (.trx uploaded as an artifact)
                                   ->  SonarCloud: begin, build, tests with OpenCover coverage, end
```

## Commands

```bash
# Install the hooks (once per clone)
pnpm install

# Lint, same as the pre-commit, over the whole solution
pnpm lint            # dotnet format whitespace ms2-plans-and-recipes-catalog.slnx --verify-no-changes
pnpm lint:fix        # fixes the format

# The unit suite (what the pre-commit runs)
pnpm test:unit       # dotnet test Test/Test.csproj --filter "FullyQualifiedName!~Catalog.Tests.IntegrationTest"

# The same steps as the build-and-test job, all together
pnpm ci:local

# Skip the hooks on a one-off basis
git commit --no-verify
```

## Rules

- The pre-commit linter is `dotnet format whitespace`. Do not add `dotnet format style` nor `analyzers` to the pre-commit: they compile the solution and the commit takes over a minute.
- lint-staged hands over absolute paths; `lint-staged.config.js` converts them to relative ones because `--include` expects them that way. Do not remove that conversion.
- The hooks carry LF line endings (`.gitattributes`). With CRLF, Git Bash on Windows fails with `/usr/bin/env: 'sh\r'`.
- The C# indentation is **4 spaces**, not tabs. Converting the codebase to tabs is out of scope: it touches every file and the diff says nothing about behaviour.
- There is **no pre-push hook**: the gate is commit-time only, and the pipeline is the rest.
- Every new pipeline step must be runnable locally with the same command. Do not use third-party actions to compile or test.
- The `sonarcloud` job needs the `SONAR_TOKEN_TEST` secret. The organization and the project key come from the `SONAR_ORGANIZATION` and `SONAR_PROJECT_KEY` variables, defaulting to `nur-tricenter` and `Nur-tricenter_ms2-plans-and-recipes-catalog`.
- The restore needs a credential for the private GitHub Packages feed, where the platform kernels live. `scripts/ci-restore.sh` probes the two candidates and prints the HTTP status of each: the workflow's own `GITHUB_TOKEN` (the workflow declares `permissions: packages: read`) and, when present, the `NUGET_USERNAME` / `NUGET_TOKEN` secrets. The first that answers 200 wins. **A personal access token is optional**: it needs the `read:packages` scope AND the *Configure SSO* authorization for the organization, and the feed answers 401 without that authorization even when the token itself is valid.
- The solution is `.slnx`, which only the **9.0.200+** SDK can read. The workflow installs the 8.0 SDK (the runtime that executes the net8.0 test host) and the 10.0 SDK (the one that reads the solution and matches the developer machine). The projects still target `net8.0`.
- In SonarCloud, **Automatic Analysis** must be disabled. With both active, `sonarscanner end` fails.
- The coverage Sonar sees comes from the single test project in OpenCover format, configured by `coverlet.runsettings` in the repository root. The format is set by that FILE, passed with the `settings` option of `dotnet test`; the `DataCollectionRunSettings...` argument form belongs to Microsoft.Testing.Platform and the VSTest runner of this test project does not read it on the CI runner. The runsettings file also decides WHAT is measured: only the five production assemblies, never the test assembly, and never the EF migrations. The RabbitMQ tests skip themselves when there is no broker, so they add no coverage in the pipeline.
- `**/bin/**`, `**/obj/**`, the migrations (`src/Catalog.Infrastructure/Persistence/DomainModel/Migrations` and `src/Catalog.Infrastructure/Persistence/StoredModel/Migrations`), `**/*.Designer.cs` and the coverage report are excluded from the analysis. The test project, `Program.cs` and the migrations are excluded from the coverage. If you add generated code, exclude it in `sonar.exclusions` of the *Start the analysis* step.
- The format gate covers the whole solution: it is all or nothing. A file that violates `.editorconfig` fails the job, and the same violation fails the commit.

## Diagnosis

| Symptom | Cause | Fix |
|---|---|---|
| The commit is rejected with `error WHITESPACE: Fix whitespace formatting` | A `.cs` in the commit has the wrong indentation | `pnpm lint:fix`, `git add` and commit again |
| `lint-staged: command not found` or the hook does not run | `pnpm install` was never run in this clone | `pnpm install` |
| `dotnet: not found` inside the hook | The SDK is not in the `PATH` of Git Bash | Open a new terminal after installing the SDK |
| The hook dies with `/usr/bin/env: 'sh\r'` | The hook was saved with CRLF | Check `.gitattributes`; the `eol=lf` rule is what keeps it LF |
| The `build-and-test` job fails at *Lint* | Somebody committed with `--no-verify` | `pnpm lint:fix` and commit |
| The job fails at *Restore* with 401 | Neither the workflow's `GITHUB_TOKEN` nor the PAT could read the private feed | Read the probe line in the log: it prints the HTTP status of both. `GITHUB_TOKEN` at 401 means the workflow is missing `permissions: packages: read` or the package is not visible to this repository; a PAT at 401 means it lacks the `read:packages` scope or was not authorized for the organization (*Configure SSO*) |
| The `sonarcloud` job fails at *Verify SONAR_TOKEN* | The secret is missing | Create it in *Settings → Secrets and variables → Actions* |
| `sonarscanner end` says Automatic Analysis is active | The two analysis methods at once | Disable Automatic Analysis in SonarCloud |
| The coverage reads *Not computed* | Automatic Analysis ran it instead of the pipeline, or the pipeline sent the analysis to another key | Disable Automatic Analysis and confirm `SONAR_PROJECT_KEY` is the *Project Key* from *Information* (not the project name) |
| Sonar shows 0 % coverage | `coverage.opencover.xml` was never generated | The *Verify the coverage report* step says so explicitly: check that the `dotnet test` step passes `settings coverlet.runsettings` and `collect:"XPlat Code Coverage"`, and that `coverlet.runsettings` is in the repository root |
| The job fails at *Tests with coverage* with exit code 1 | The `dotnet test` line carries the `DataCollectionRunSettings...` argument instead of the `settings` file | Use the `coverlet.runsettings` file: that argument form is Microsoft.Testing.Platform's and the runner of this test project does not accept it |
