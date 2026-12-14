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
- Both jobs need the `NUGET_USERNAME` and `NUGET_TOKEN` secrets: `NuGet.config` expands them from the environment and the platform kernels live in a private GitHub Packages feed that answers 401 without them.
- The solution is `.slnx`, which only the **9.0.200+** SDK can read. The workflow installs the 8.0 SDK (the runtime that executes the net8.0 test host) and the 10.0 SDK (the one that reads the solution and matches the developer machine). The projects still target `net8.0`.
- In SonarCloud, **Automatic Analysis** must be disabled. With both active, `sonarscanner end` fails.
- The coverage Sonar sees comes from the single test project in OpenCover format. The RabbitMQ tests skip themselves when there is no broker, so they add no coverage in the pipeline.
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
| The job fails at *Restore* with 401 | The `NUGET_USERNAME` / `NUGET_TOKEN` secrets are missing | Create them in *Settings → Secrets and variables → Actions* |
| The `sonarcloud` job fails at *Verify SONAR_TOKEN* | The secret is missing | Create it in *Settings → Secrets and variables → Actions* |
| `sonarscanner end` says Automatic Analysis is active | The two analysis methods at once | Disable Automatic Analysis in SonarCloud |
| The coverage reads *Not computed* | Automatic Analysis ran it instead of the pipeline, or the pipeline sent the analysis to another key | Disable Automatic Analysis and confirm `SONAR_PROJECT_KEY` is the *Project Key* from *Information* (not the project name) |
| Sonar shows 0 % coverage | `coverage.opencover.xml` was never generated | Check that the `dotnet test` step has `--collect:"XPlat Code Coverage"` and `Format=opencover` |
