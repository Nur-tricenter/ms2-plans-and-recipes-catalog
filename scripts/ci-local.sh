#!/usr/bin/env bash
# Runs locally the same steps as the build-and-test job of .github/workflows/ci.yml.
# Usage: pnpm ci:local   (or bash scripts/ci-local.sh)
#
# A pipeline step that cannot be run locally is a step nobody runs, and a
# failing pipeline that nobody can reproduce is a pipeline people learn to
# ignore. Every command below is the same command the workflow runs.
set -euo pipefail
cd "$(dirname "$0")/.."

SLN=ms2-plans-and-recipes-catalog.slnx
TEST_PROJECT=Test/Test.csproj
paso() { printf '\n==> %s\n' "$1"; }

paso "Restore";  bash scripts/ci-restore.sh "$SLN"
paso "Lint";     dotnet format whitespace "$SLN" --verify-no-changes
paso "Build";    dotnet build "$SLN" -c Release --no-restore -nologo
paso "Tests";    dotnet test "$TEST_PROJECT" -c Release --no-build --nologo \
                      --logger "trx;LogFileName=tests.trx" --results-directory TestResults
printf '\nCI local OK\n'
