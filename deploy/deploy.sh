#!/usr/bin/env bash
set -euo pipefail

# Uso:
#   ./deploy/deploy.sh                      # Faz pull do GHCR (IMAGE_TAG do .env.prod) e atualiza stack
#   ./deploy/deploy.sh sha-abc1234          # Faz pull de uma tag específica (recomendado em produção)
#   ./deploy/deploy.sh --build              # Faz build local das imagens na própria VPS

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="${ENV_FILE:-$ROOT_DIR/deploy/.env.prod}"
COMPOSE_FILE="$ROOT_DIR/docker-compose.prod.yml"

MODE="pull"
TAG_OVERRIDE=""

for arg in "$@"; do
  case "$arg" in
    --build) MODE="build" ;;
    --pull)  MODE="pull" ;;
    *)       TAG_OVERRIDE="$arg" ;;
  esac
done

if [[ ! -f "$ENV_FILE" ]]; then
  echo "Erro: arquivo '$ENV_FILE' não encontrado. Copie deploy/.env.prod.example e preencha os segredos." >&2
  exit 1
fi

# Impede deploy se o arquivo de segredos estiver legível para outros usuários
PERMS="$(stat -c '%a' "$ENV_FILE")"
if [[ "$PERMS" != "600" && "$PERMS" != "400" ]]; then
  echo "Erro: permissões inseguras em '$ENV_FILE' ($PERMS). Execute: chmod 600 $ENV_FILE" >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

if [[ -n "$TAG_OVERRIDE" ]]; then
  export IMAGE_TAG="$TAG_OVERRIDE"
fi

INGRESS="${INGRESS_PROFILE:-caddy}"
if [[ "$INGRESS" == "cloudflare" && -z "${CLOUDFLARE_TUNNEL_TOKEN:-}" ]]; then
  echo "Erro: defina CLOUDFLARE_TUNNEL_TOKEN em '$ENV_FILE' ao usar INGRESS_PROFILE=cloudflare." >&2
  exit 1
elif [[ "$INGRESS" == "caddy" && -z "${ACME_EMAIL:-}" ]]; then
  echo "Erro: defina ACME_EMAIL em '$ENV_FILE' ao usar INGRESS_PROFILE=caddy." >&2
  exit 1
elif [[ "$INGRESS" != "cloudflare" && "$INGRESS" != "caddy" ]]; then
  echo "Erro: INGRESS_PROFILE inválido ('$INGRESS'). Use 'cloudflare' ou 'caddy'." >&2
  exit 1
fi

compose() {
  docker compose -f "$COMPOSE_FILE" --env-file "$ENV_FILE" --profile "$INGRESS" "$@"
}

echo "==> Deploy iniciado (modo=$MODE, tag=${IMAGE_TAG:-latest}, ingress=$INGRESS)"

if [[ "$MODE" == "build" ]]; then
  echo "==> Construindo imagens localmente (api, web, migrator)..."
  compose --profile tools build api web migrator
else
  echo "==> Baixando imagens do registro (api, web, migrator)..."
  compose --profile tools pull api web migrator
fi

echo "==> Garantindo PostgreSQL saudável..."
compose up -d db
until [[ "$(docker inspect -f '{{.State.Health.Status}}' agendamentopsi_db 2>/dev/null || echo starting)" == "healthy" ]]; do
  sleep 2
done

echo "==> Executando migrations (aborta o deploy se falhar)..."
compose --profile tools run --rm migrator

INGRESS_SERVICE="$INGRESS"
if [[ "$INGRESS" == "cloudflare" ]]; then
  INGRESS_SERVICE="cloudflared"
fi

echo "==> Subindo API, Frontend e Ingress ($INGRESS_SERVICE)..."
compose up -d --remove-orphans api web "$INGRESS_SERVICE"

echo "==> Verificando saúde da API (/health)..."
for i in $(seq 1 30); do
  if [[ "$(docker inspect -f '{{.State.Health.Status}}' agendamentopsi_api 2>/dev/null || echo starting)" == "healthy" ]]; then
    echo "==> Deploy concluído com sucesso! API e Frontend saudáveis."
    docker image prune -f >/dev/null 2>&1 || true
    exit 0
  fi
  sleep 2
done

echo "Erro: a API não ficou saudável no tempo esperado. Verifique os logs:" >&2
docker logs --tail 50 agendamentopsi_api >&2 || true
exit 1
