#!/bin/bash
# Puts a backup in the place of the database. The one that was there stays, with another name.
#   bash server/restore.sh            the last backup
#   bash server/restore.sh daily/2026-12-24_0815.dump
set -euo pipefail
. /etc/loqzen.env
export AWS_REGION
file=${1:-daily/$(aws s3 ls "s3://$BACKUP_BUCKET/daily/" | awk '{print $4}' | sort | tail -1)}
db() { docker exec -i shiftwork-postgres "$@"; }

read -rp "Everything after $file goes away from Loqzen. Write yes to go on: " answer
[ "$answer" = yes ] || exit 1

copy=$(mktemp)
trap 'rm -f "$copy"' EXIT
aws s3 cp --only-show-errors "s3://$BACKUP_BUCKET/$file" "$copy"
# First to another name: if the copy is bad, Loqzen goes on as it was.
db dropdb -U loqzen --if-exists --force restoring
db createdb -U loqzen restoring
db pg_restore -U loqzen -d restoring --exit-on-error < "$copy"

old=before_$(date -u +%Y%m%d_%H%M%S)
docker stop shiftwork-api >/dev/null
db psql -U loqzen -d postgres -v ON_ERROR_STOP=1 -qc "ALTER DATABASE loqzen RENAME TO $old" -c "ALTER DATABASE restoring RENAME TO loqzen"
docker start shiftwork-api >/dev/null
echo "Loqzen has $file. The database from before is $old. To delete it: docker exec shiftwork-postgres dropdb -U loqzen $old"
