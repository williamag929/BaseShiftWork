#!/bin/bash
# Copies the database to S3, downloads that copy again and restores it. Only then it counts as a backup.
set -euo pipefail
. /etc/loqzen.env
export AWS_REGION
work=$(mktemp -d)
db() { docker exec -i shiftwork-postgres "$@"; }
trap 'rm -rf "$work"; db dropdb -U loqzen --if-exists --force restore_check >/dev/null 2>&1 || true' EXIT

file=daily/$(date -u +%Y-%m-%d_%H%M).dump
db pg_dump -U loqzen -Fc loqzen > "$work/new"
aws s3 cp --only-show-errors "$work/new" "s3://$BACKUP_BUCKET/$file"
rm "$work/new"

aws s3 cp --only-show-errors "s3://$BACKUP_BUCKET/$file" "$work/again"
db dropdb -U loqzen --if-exists --force restore_check
db createdb -U loqzen restore_check
db pg_restore -U loqzen -d restore_check --exit-on-error < "$work/again"

tables="SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'"
now=$(db psql -U loqzen -d loqzen -Atc "$tables")
restored=$(db psql -U loqzen -d restore_check -Atc "$tables")
people=$(db psql -U loqzen -d restore_check -Atc 'SELECT count(*) FROM "People"')
[ "$now" = "$restored" ] || { echo "The copy has $restored tables and the database $now."; exit 1; }

[ "$(date -u +%d)" != 01 ] || aws s3 cp --only-show-errors "$work/again" "s3://$BACKUP_BUCKET/monthly/$(date -u +%Y-%m).dump"
aws cloudwatch put-metric-data --namespace Loqzen --metric-name BackupOk --value 1
echo "$file is good: $restored tables, $people people."
