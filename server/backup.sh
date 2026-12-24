#!/bin/bash
# Copies the database to S3, downloads that copy again and restores it. Only then it counts as a backup.
set -euo pipefail
. /etc/loqzen.env
export AWS_REGION
work=$(mktemp -d)
db() { docker exec -i shiftwork-postgres "$@"; }
trap 'rm -rf "$work"; db dropdb -U loqzen --if-exists --force restore_check >/dev/null 2>&1 || true' EXIT

# The settings of this server are nowhere else. They have no keys.
aws s3 cp --only-show-errors /opt/loqzen/.env "s3://$BACKUP_BUCKET/settings.env"

# The file and the restored copy are on the disk that the database needs to go on working.
size=$(db psql -U loqzen -d loqzen -Atc "SELECT pg_database_size('loqzen') / 1048576")
free=$(df --output=avail -m "$work" | tail -1 | tr -d ' ')
[ "$free" -gt $((size * 2 + 1024)) ] || { echo "NO BACKUP: the disk has $free MB free, and it needs $((size * 2 + 1024))."; exit 1; }

file=daily/$(date -u +%Y-%m-%d_%H%M%S).dump
db pg_dump -U loqzen -Fc loqzen > "$work/new"
aws s3 cp --only-show-errors "$work/new" "s3://$BACKUP_BUCKET/unverified.dump"
rm "$work/new"

aws s3 cp --only-show-errors "s3://$BACKUP_BUCKET/unverified.dump" "$work/again"
db dropdb -U loqzen --if-exists --force restore_check
db createdb -U loqzen restore_check
db pg_restore -U loqzen -d restore_check --exit-on-error < "$work/again"

tables="SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'"
now=$(db psql -U loqzen -d loqzen -Atc "$tables")
restored=$(db psql -U loqzen -d restore_check -Atc "$tables")
people=$(db psql -U loqzen -d restore_check -Atc 'SELECT count(*) FROM "People"')
[ "$now" = "$restored" ] || { echo "NO BACKUP: the copy has $restored tables and the database $now."; exit 1; }

aws s3 cp --only-show-errors "$work/again" "s3://$BACKUP_BUCKET/$file"
month=monthly/$(date -u +%Y-%m).dump
[ -n "$(aws s3 ls "s3://$BACKUP_BUCKET/$month" || true)" ] || aws s3 cp --only-show-errors "$work/again" "s3://$BACKUP_BUCKET/$month"
aws cloudwatch put-metric-data --namespace Loqzen --metric-name BackupOk --value 1
echo "$file is good: $restored tables, $people people."
