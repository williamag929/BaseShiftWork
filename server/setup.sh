#!/bin/bash
# Prepares a new Ubuntu 24.04 server. Run it once as root, or paste it as the "user data" of the EC2.
set -euo pipefail
export DEBIAN_FRONTEND=noninteractive

# The first start of Ubuntu updates itself, and apt has to wait for it.
echo 'DPkg::Lock::Timeout "600";' > /etc/apt/apt.conf.d/90-loqzen

apt-get update
apt-get install -y ca-certificates curl git unattended-upgrades

install -m 0755 -d /etc/apt/keyrings
curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo "$VERSION_CODENAME") stable" > /etc/apt/sources.list.d/docker.list

# Without a limit, the logs of the containers fill the disk.
mkdir -p /etc/docker
[ -e /etc/docker/daemon.json ] || echo '{ "log-driver": "json-file", "log-opts": { "max-size": "20m", "max-file": "5" } }' > /etc/docker/daemon.json

apt-get update
apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
systemctl enable --now docker

# Building the web needs more memory than a small server has.
if [ ! -e /swapfile ]; then
  fallocate -l 4G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

[ -d /opt/loqzen/.git ] || git clone https://github.com/williamag929/BaseShiftWork.git /opt/loqzen
echo "Ready. Next: /opt/loqzen/Docs/SERVER.md"
