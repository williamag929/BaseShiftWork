#!/bin/bash
# "docker compose" with the keys of Secrets Manager. They go from there to the containers, and are not written in .env.
#   loqzen up -d      loqzen ps      loqzen logs --tail 100 api
set -euo pipefail
. /etc/loqzen.env

json=$(aws secretsmanager get-secret-value --region "$AWS_REGION" --secret-id "$KEYS" --query SecretString --output text)
eval "$(jq -er 'to_entries[] | select(.key | test("^[A-Z][A-Z0-9_]*$")) | "export \(.key)=\(.value | tostring | @sh)"' <<< "$json")"
: "${POSTGRES_PASSWORD:?is not in the secret}"
export DB_CONNECTION_STRING="Host=postgres;Database=loqzen;Username=loqzen;Password=$POSTGRES_PASSWORD"

cd /opt/loqzen
exec docker compose "$@"
