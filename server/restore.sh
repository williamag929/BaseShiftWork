#!/bin/bash
# Puts a backup in the place of the database. The one that was there stays, with another name.
#   bash server/restore.sh            the last backup
#   bash server/restore.sh daily/2026-12-24_081500.dump
set -euo pipefail
. /etc/loqzen.env
export AWS_REGION
db() { docker exec -i shiftwork-postgres "$@"; }

if systemctl is-active --quiet loqzen-backup.service || [ "$(systemctl show -p ActiveState --value loqzen-backup.service)" = activating ]; then
  echo "A backup is running. Wait until it ends."; exit 1
fi
docker inspect shiftwork-api >/dev/null || { echo "Start Loqzen first: loqzen up -d --build"; exit 1; }
file=${1:-daily/$(aws s3 ls "s3://$BACKUP_BUCKET/daily/" | awk '{print $4}' | sort | tail -1)}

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
# Whatever happens from here, the API starts again.
trap 'rm -f "$copy"; docker start shiftwork-api >/dev/null' EXIT
docker stop shiftwork-api >/dev/null
db psql -U loqzen -d postgres -v ON_ERROR_STOP=1 -qAt -c "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = 'loqzen'" >/dev/null
# Both names change, or none.
db psql -U loqzen -d postgres -v ON_ERROR_STOP=1 -qc "ALTER DATABASE loqzen RENAME TO $old; ALTER DATABASE restoring RENAME TO loqzen" ||
  { echo "NOT RESTORED: Loqzen goes on with the database it had. Try again."; exit 1; }
echo "Loqzen has $file. The database from before is $old. To delete it: docker exec shiftwork-postgres dropdb -U loqzen $old"
