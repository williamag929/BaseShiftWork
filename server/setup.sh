#!/bin/bash
# Prepares a new Ubuntu 24.04 server. server/aws.yml runs it, and it can run again without harm.
# "setup.sh update" only refreshes what this folder installs, after a new version.
set -euo pipefail
. /etc/loqzen.env

install_ours() {
  local from=/opt/loqzen/server
  ln -sf $from/loqzen.sh /usr/local/bin/loqzen
  cp $from/systemd/* /etc/systemd/system/
  systemctl daemon-reload
  systemctl enable loqzen-backup.timer loqzen-watch.timer loqzen-role.service
  systemctl restart loqzen-backup.timer loqzen-watch.timer loqzen-role.service
  /opt/aws/amazon-cloudwatch-agent/bin/amazon-cloudwatch-agent-ctl -a fetch-config -m ec2 -s -c file:$from/cloudwatch-agent.json ||
    echo "WARNING: the logs do not reach CloudWatch. Loqzen works without them."
}

if [ "${1:-}" = update ]; then install_ours; exit; fi

export DEBIAN_FRONTEND=noninteractive
# The first start of Ubuntu updates itself, and apt has to wait for it.
echo 'DPkg::Lock::Timeout "600";' > /etc/apt/apt.conf.d/90-loqzen

apt-get update
apt-get install -y ca-certificates curl git jq openssl unzip unattended-upgrades

install -m 0755 -d /etc/apt/keyrings
curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" > /etc/apt/sources.list.d/docker.list

# Without a limit, the logs of the containers fill the disk. The tag says in CloudWatch which container wrote.
mkdir -p /etc/docker
[ -e /etc/docker/daemon.json ] || echo '{ "log-driver": "json-file", "log-opts": { "max-size": "20m", "max-file": "5", "tag": "{{.Name}}" } }' > /etc/docker/daemon.json

apt-get update
apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
systemctl enable --now docker

tools=$(mktemp -d)
if ! command -v aws >/dev/null; then
  curl -fsSL "https://awscli.amazonaws.com/awscli-exe-linux-$(uname -m).zip" -o "$tools/aws.zip"
  unzip -q "$tools/aws.zip" -d "$tools"
  "$tools/aws/install"
fi
if [ ! -e /opt/aws/amazon-cloudwatch-agent ]; then
  curl -fsSL "https://amazoncloudwatch-agent.s3.amazonaws.com/ubuntu/$(dpkg --print-architecture)/latest/amazon-cloudwatch-agent.deb" -o "$tools/agent.deb"
  dpkg -i "$tools/agent.deb"
fi
rm -rf "$tools"

# Building the web needs more memory than a small server has.
if [ ! -e /swapfile ]; then
  fallocate -l 4G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

[ -d /opt/loqzen/.git ] || git clone -b "$BRANCH" "https://github.com/$REPOSITORY.git" /opt/loqzen
# No keys here: they are in Secrets Manager. If a server was lost, its settings are with the backups.
[ -e /opt/loqzen/.env ] || aws s3 cp --region "$AWS_REGION" --only-show-errors "s3://$BACKUP_BUCKET/settings.env" /opt/loqzen/.env 2>/dev/null || cat > /opt/loqzen/.env <<END
COMPOSE_FILE=docker-compose.yml:server/docker-compose.yml
ASPNETCORE_ENVIRONMENT=Production
APP_HOST=$APP_HOST
APP_BASE_URL=https://$APP_HOST
TAG_HOST=t.${APP_HOST#*.}
MCP_HOST=mcp.${APP_HOST#*.}
API_HOSTS=
OLD_APP_HOSTS=
CERT_EMAIL=$CERT_EMAIL
AWS_REGION=$AWS_REGION
DOCUMENTS_BUCKET_NAME=$DOCUMENTS_BUCKET_NAME
PHOTO_BUCKET_NAME=$PHOTO_BUCKET_NAME
FIREBASE_PROJECT_ID=
FIREBASE_AUTH_DOMAIN=
SMTP_HOST=
SMTP_PORT=587
SMTP_USERNAME=
SMTP_FROM=
GRAFANA_ALERT_EMAIL=$CERT_EMAIL
STRIPE_PRICE_STARTER=
STRIPE_PRICE_PRO=
STRIPE_PRICE_BUSINESS=
END

install_ours
echo "Ready. Next: /opt/loqzen/Docs/SERVER.md"
