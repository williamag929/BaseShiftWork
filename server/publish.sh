#!/bin/bash
# Publishes the last version of the branch. GitHub runs this, and it can also be run by hand.
set -euo pipefail
. /etc/loqzen.env
exec 9> /run/loqzen-publish.lock
flock -n 9 || { echo "Another publication is running."; exit 1; }

cd /opt/loqzen
before=$(git rev-parse HEAD)
git fetch -q origin "$BRANCH"
git merge -q --ff-only FETCH_HEAD
echo "Publishing $(git log -1 --format='%h %s')"

# Built first, so what is running only stops for the change.
/usr/local/bin/loqzen build -q
/usr/local/bin/loqzen up -d
if ! git diff --quiet "$before" HEAD -- server; then
  bash server/setup.sh update
  /usr/local/bin/loqzen up -d --force-recreate --no-deps proxy certbot
fi

for _ in $(seq 60); do
  if curl -fsS -m 5 -o /dev/null --resolve "$APP_HOST:443:127.0.0.1" "https://$APP_HOST/health"; then
    docker image prune -f >/dev/null
    docker builder prune -f --filter until=168h >/dev/null
    echo "Published."
    exit 0
  fi
  sleep 5
done
/usr/local/bin/loqzen ps
echo "It was published, and it does not answer. To go back: cd /opt/loqzen && git checkout $before && loqzen up -d --build"
exit 1
