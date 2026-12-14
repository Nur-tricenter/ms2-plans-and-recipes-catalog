#!/usr/bin/env bash
# Restores the solution against the private platform feed.
#
# The Nur.Tricenter.* kernels live in a private GitHub Packages feed, and
# downloading a package from it needs a credential the feed accepts. Two
# candidates exist, and this script probes both BEFORE restoring, because
# "Process completed with exit code 1" on a restore says nothing about WHICH
# credential was wrong:
#
#   1. NUGET_USERNAME / NUGET_TOKEN — a personal access token with the
#      read:packages scope, authorized for the organization. This is what a
#      developer uses locally.
#   2. GITHUB_TOKEN — the workflow's own token, with the packages: read
#      permission. It is not a secret, it does not expire, and it needs no
#      SSO authorization, which makes it the credential a pipeline should
#      prefer.
#
# The first one that answers 200 on the package index wins. Both codes are
# printed, so a failing run says which credential to fix instead of leaving it
# to guesswork.
#
# The restore itself is still the gate: the script never weakens it, and a
# restore that succeeds purely from the local package cache (the normal case
# on a developer machine) keeps working even when no credential is accepted.
#
# Usage: scripts/ci-restore.sh <solution-file>
set -euo pipefail

SOLUTION="${1:?usage: ci-restore.sh <solution-file>}"
FEED_PACKAGE_URL="https://nuget.pkg.github.com/Nur-tricenter/download/nur.tricenter.access/index.json"

probe() {
  # 200 means the credential can read the package; anything else means it cannot.
  # A curl failure (no network, DNS) answers 000 rather than aborting the script.
  curl --silent --output /dev/null --write-out '%{http_code}' \
    --user "$1:$2" "$FEED_PACKAGE_URL" 2>/dev/null || echo "000"
}

pat_status="$(probe "${NUGET_USERNAME:-}" "${NUGET_TOKEN:-}")"
token_status="$(probe "${GITHUB_ACTOR:-}" "${GITHUB_TOKEN:-}")"
echo "Private feed probe -> PAT: HTTP $pat_status | GITHUB_TOKEN: HTTP $token_status"

if [ "$pat_status" = "200" ]; then
  echo "Restoring with the configured NUGET_USERNAME / NUGET_TOKEN."
  export NUGET_USERNAME="${NUGET_USERNAME:?}"
  export NUGET_TOKEN="${NUGET_TOKEN:?}"
elif [ "$token_status" = "200" ]; then
  echo "Restoring with GITHUB_TOKEN."
  export NUGET_USERNAME="${GITHUB_ACTOR}"
  export NUGET_TOKEN="${GITHUB_TOKEN}"
else
  # Not fatal here: the package cache may already hold everything the solution
  # needs, and that is the normal case on a developer machine. On a clean
  # runner the restore below is the real gate and it will fail with a 401.
  echo "::warning::No credential could read the private feed (PAT: HTTP $pat_status, GITHUB_TOKEN: HTTP $token_status)."
  echo "::warning::For the PAT: give it the read:packages scope and authorize it for the Nur-Tricenter organization (Settings > Developer settings > Personal access tokens > Configure SSO)."
  echo "::warning::For GITHUB_TOKEN: the workflow needs 'permissions: packages: read' and the package has to be visible to this repository."
fi

if ! dotnet restore "$SOLUTION"; then
  echo "::error::dotnet restore failed. If the log says 401 (Unauthorized), the private feed rejected the credential: check the two probe codes above."
  exit 1
fi
