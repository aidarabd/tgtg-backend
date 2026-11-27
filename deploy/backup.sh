#!/usr/bin/env bash
# Postgres backup in pg_dump custom format (restore with pg_restore, see deploy/README.md).
# PostgreSQL runs directly on the server (not in Docker). Run as root from anywhere: bash deploy/backup.sh.
# Keeps 14 days locally.
set -euo pipefail

cd "$(dirname "$0")/.."
DIR="${BACKUP_DIR:-./backups}"
KEEP_DAYS="${KEEP_DAYS:-14}"
mkdir -p "$DIR"

FILE="$DIR/toogoodtogo-$(date +%Y%m%d-%H%M%S).dump"
(cd /tmp && sudo -u postgres pg_dump -Fc toogoodtogo) > "$FILE.tmp"
mv "$FILE.tmp" "$FILE"

find "$DIR" -name 'toogoodtogo-*.dump' -mtime +"$KEEP_DAYS" -delete
echo "backup written: $FILE ($(du -h "$FILE" | cut -f1))"
