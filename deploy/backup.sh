#!/usr/bin/env bash
# Postgres backup in pg_dump custom format (restore with pg_restore, see deploy/README.md).
# Run from anywhere: bash deploy/backup.sh. Keeps 14 days locally.
set -euo pipefail

cd "$(dirname "$0")/.."
DIR="${BACKUP_DIR:-./backups}"
KEEP_DAYS="${KEEP_DAYS:-14}"
mkdir -p "$DIR"

FILE="$DIR/toogoodtogo-$(date +%Y%m%d-%H%M%S).dump"
docker compose -f deploy/docker-compose.prod.yml --env-file deploy/.env exec -T db \
  pg_dump -U toogoodtogo -Fc toogoodtogo > "$FILE.tmp"
mv "$FILE.tmp" "$FILE"

find "$DIR" -name 'toogoodtogo-*.dump' -mtime +"$KEEP_DAYS" -delete
echo "backup written: $FILE ($(du -h "$FILE" | cut -f1))"
