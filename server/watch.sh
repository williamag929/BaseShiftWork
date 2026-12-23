#!/bin/bash
# Every 5 minutes, the numbers behind the alarms.
set -uo pipefail
. /etc/loqzen.env
[ ! -e /opt/loqzen/.env ] || . <(grep -E '^(API_HOSTS|OLD_APP_HOSTS|TAG_HOST|MCP_HOST)=' /opt/loqzen/.env | sed -E "s/=[\"']?([^\"']*)[\"']?\$/='\1'/")
export AWS_REGION

healthy=0
curl -fsS -m 20 -o /dev/null --resolve "$APP_HOST:443:127.0.0.1" "https://$APP_HOST/health" && healthy=1

data=("MetricName=Healthy,Value=$healthy"
  "MetricName=DiskUsed,Unit=Percent,Value=$(df --output=pcent / | tail -1 | tr -dc 0-9)"
  "MetricName=MemoryUsed,Unit=Percent,Value=$(free | awk '/Mem:/ { printf "%d", 100 - $7 * 100 / $2 }')")

for host in $APP_HOST ${API_HOSTS:-} ${OLD_APP_HOSTS:-} ${TAG_HOST:-} ${MCP_HOST:-}; do
  end=$(openssl s_client -connect 127.0.0.1:443 -servername "$host" </dev/null 2>/dev/null | openssl x509 -noout -enddate 2>/dev/null | cut -d= -f2)
  [ -z "$end" ] || data+=("MetricName=CertificateDays,Value=$(( ($(date -d "$end" +%s) - $(date +%s)) / 86400 ))")
done

aws cloudwatch put-metric-data --namespace Loqzen --metric-data "${data[@]}"
