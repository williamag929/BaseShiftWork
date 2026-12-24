#!/bin/bash
# Publishes the last version of the branch. GitHub runs this, and it can also be run by hand.
set -euo pipefail
. /etc/loqzen.env
exec 9> /run/loqzen-publish.lock
flock -n 9 || { echo "Another publication is running."; exit 1; }
# Before the first start the data of the old system may still have to go in.
docker inspect shiftwork-api >/dev/null 2>&1 || { echo "Loqzen was never started here. See Docs/SERVER.md, 4."; exit 1; }

cd /opt/loqzen
published=.git/loqzen-published
before=$(cat $published 2>/dev/null || git rev-parse HEAD)
git fetch -q origin "$BRANCH"
git merge -q --ff-only FETCH_HEAD
echo "Publishing $(git log -1 --format='%h %s')"

# Built first, so what is running only stops for the change.
/usr/local/bin/loqzen build -q
# The new API can change the database when it starts, and the version before cannot read it then.
backup=$(bash server/backup.sh) || { echo "$backup"; echo "Not published: first there has to be a good backup."; exit 1; }
echo "$backup"
if ! git diff --quiet "$before" HEAD -- server; then bash server/setup.sh update; fi
/usr/local/bin/loqzen up -d
if ! git diff --quiet "$before" HEAD -- server; then
  /usr/local/bin/loqzen up -d --force-recreate --no-deps proxy certbot
fi

for _ in $(seq 60); do
  if curl -fsS -m 5 -o /dev/null --resolve "$APP_HOST:443:127.0.0.1" "https://$APP_HOST/health"; then
    git rev-parse HEAD > $published
    docker image prune -f >/dev/null
    docker builder prune -f --filter until=168h >/dev/null
    echo "Published."
    exit 0
  fi
  sleep 5
done
/usr/local/bin/loqzen ps
cat <<END
It was published, and it does not answer. Look at: loqzen logs --tail 100 api
To go back to the version before:
  cd /opt/loqzen && git checkout $before && loqzen up -d --build
If this version changed the database, also:
  bash server/restore.sh ${backup%% *}
Before publishing again: git checkout $BRANCH
END
exit 1
