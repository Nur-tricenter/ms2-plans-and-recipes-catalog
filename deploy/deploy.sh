#!/usr/bin/env bash
# Updates and relaunches MS2 in the deployment VM. GitHub Actions calls it over SSH:
#
#   printf '%s' "$TOKEN" | ssh vm "REGISTRY_USER=actor /opt/ms2/deploy.sh sha-abc1234"
#
# 1. Logs in to the registry (if it receives a token on stdin).
# 2. Pulls the requested version's images.
# 3. Applies the migrations with the NEW image (aborts without touching the running
#    version if they fail).
# 4. Starts the stack and waits for /health. If it does not answer, goes back to the
#    previous version and fails.
set -euo pipefail

cd "$(dirname "$0")"

TAG="${1:?Uso: deploy.sh <tag>}"
REGISTRY="${REGISTRY:-ghcr.io}"
HEALTH_URL="${HEALTH_URL:-http://localhost:8080/health}"
COMPOSE=(docker compose -f prod-compose.yml)

log() { echo "[deploy $(date -u +%H:%M:%S)] $*"; }

TOKEN=""
if [ ! -t 0 ]; then
  TOKEN="$(cat)"
fi
if [ -n "$TOKEN" ]; then
  log "Login en $REGISTRY"
  echo "$TOKEN" | docker login "$REGISTRY" -u "${REGISTRY_USER:-github-actions}" --password-stdin >/dev/null
  trap 'docker logout "$REGISTRY" >/dev/null 2>&1 || true' EXIT
fi

PREVIOUS_TAG="$(cat .current-tag 2>/dev/null || true)"
log "Versión actual: ${PREVIOUS_TAG:-ninguna} -> nueva: $TAG"

export MS2_TAG="$TAG"
log "Descargando imágenes"
"${COMPOSE[@]}" pull api worker

# First deploy: the migrate one-shot needs Postgres (and the worker needs the
# broker), so the base infrastructure is started before anything else.
log "Levantando la infraestructura base (postgres, rabbitmq)"
"${COMPOSE[@]}" up -d postgres rabbitmq

log "Aplicando migraciones con $TAG"
if ! "${COMPOSE[@]}" run --rm --no-deps migrate; then
  log "ERROR: migraciones fallidas. La versión anterior sigue en ejecución."
  exit 1
fi

log "Levantando el stack"
"${COMPOSE[@]}" up -d --remove-orphans

healthy() {
  for _ in $(seq 1 45); do
    if curl -fsS --max-time 3 "$HEALTH_URL" >/dev/null 2>&1; then
      return 0
    fi
    sleep 2
  done
  return 1
}

if healthy; then
  echo "$TAG" >.current-tag
  log "MS2 $TAG responde en $HEALTH_URL"
  "${COMPOSE[@]}" ps
  docker image prune -f >/dev/null
  exit 0
fi

log "ERROR: MS2 $TAG no respondió a tiempo. Últimos logs de la API:"
"${COMPOSE[@]}" logs --tail 40 api || true

if [ -n "$PREVIOUS_TAG" ] && [ "$PREVIOUS_TAG" != "$TAG" ]; then
  log "Volviendo a la versión anterior $PREVIOUS_TAG"
  export MS2_TAG="$PREVIOUS_TAG"
  "${COMPOSE[@]}" up -d --remove-orphans || true
  healthy && log "Rollback a $PREVIOUS_TAG listo" || log "El rollback tampoco responde"
fi
exit 1
