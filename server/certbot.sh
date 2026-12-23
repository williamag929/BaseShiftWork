#!/bin/sh
# One certificate per address, so one that does not point here yet does not stop the others.
trap 'exit 0' TERM INT
while :; do
  pause=43200
  for host in $APP_HOST $API_HOSTS $OLD_APP_HOSTS $TAG_HOST $MCP_HOST; do
    # Does nothing while the certificate has more than a month left.
    certbot certonly --non-interactive --agree-tos --email "$CERT_EMAIL" --webroot -w /var/www/acme \
      --cert-name "$host" -d "$host" --keep-until-expiring $CERTBOT_ARGS || pause=900
  done
  sleep "$pause" &
  wait $!
done
