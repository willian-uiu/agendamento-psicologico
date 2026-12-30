#!/usr/bin/env bash
set -euo pipefail

# Backup diário do PostgreSQL cifrado com 'age' (chave pública) e enviado ao Cloudflare R2.
# Pré-requisitos na VPS: 'age' e 'aws' (AWS CLI v2) instalados.
# Exemplo de cron (todo dia às 03:00):
#   0 3 * * * /caminho/do/repo/deploy/backup-r2.sh >> /var/log/agendamento-backup.log 2>&1

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
ENV_FILE="${ENV_FILE:-$ROOT_DIR/deploy/.env.prod}"

if [[ ! -f "$ENV_FILE" ]]; then
  echo "Erro: '$ENV_FILE' não encontrado." >&2
  exit 1
fi

set -a
# shellcheck disable=SC1090
source "$ENV_FILE"
set +a

: "${POSTGRES_USER:?Defina POSTGRES_USER}"
: "${POSTGRES_DB:?Defina POSTGRES_DB}"
: "${BACKUP_AGE_PUBLIC_KEY:?Defina BACKUP_AGE_PUBLIC_KEY (chave pública age)}"
: "${R2_ENDPOINT:?Defina R2_ENDPOINT}"
: "${R2_BUCKET:?Defina R2_BUCKET}"
: "${AWS_ACCESS_KEY_ID:?Defina AWS_ACCESS_KEY_ID}"
: "${AWS_SECRET_ACCESS_KEY:?Defina AWS_SECRET_ACCESS_KEY}"

for cmd in docker age aws; do
  if ! command -v "$cmd" >/dev/null 2>&1; then
    echo "Erro: comando obrigatório '$cmd' não instalado." >&2
    exit 1
  fi
done

TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

TIMESTAMP="$(date -u +%Y%m%dT%H%M%SZ)"
OUT_FILE="$TMP_DIR/${POSTGRES_DB}-${TIMESTAMP}.dump.age"

echo "[$(date -Is)] Gerando pg_dump cifrado de '$POSTGRES_DB'..."
docker exec -e PGPASSWORD="$POSTGRES_PASSWORD" agendamentopsi_db \
  pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc --no-owner --no-acl \
  | age -r "$BACKUP_AGE_PUBLIC_KEY" -o "$OUT_FILE"

echo "[$(date -Is)] Enviando para R2 (s3://$R2_BUCKET/postgres/)..."
AWS_DEFAULT_REGION=auto aws s3 cp "$OUT_FILE" "s3://$R2_BUCKET/postgres/$(basename "$OUT_FILE")" \
  --endpoint-url "$R2_ENDPOINT" \
  --only-show-errors

echo "[$(date -Is)] Backup concluído: $(basename "$OUT_FILE") ($(du -h "$OUT_FILE" | cut -f1))"
