#!/bin/sh
# Writes the nginx configuration from the addresses in .env, and again each time a certificate arrives or is renewed.
# An address without a certificate only answers to Let's Encrypt. That way nginx always starts.
out=/etc/nginx/conf.d/default.conf
live=/etc/letsencrypt/live

top() {
  cat <<'NGINX'
# Links in emails and invitations carry one-time tokens, which don't belong in a log.
map $request_uri $loqzen_log {
    default 1;
    ~[?&]token= 0;
    ~^/api/auth/invitations/ 0;
}
access_log off;
server_tokens off;
# Containers get another address when they are deployed again, so their names are asked at each request.
resolver 127.0.0.11 valid=10s;
ssl_protocols TLSv1.2 TLSv1.3;
ssl_session_cache shared:loqzen:10m;
ssl_session_timeout 1d;
gzip off;

# Any other address, or the bare number of the server.
server {
    listen 80 default_server;
    location = /up { return 200; }
    location / { return 444; }
}
server {
    listen 443 ssl default_server;
    ssl_reject_handshake on;
}
NGINX
}

pass() {
  cat <<NGINX
        set \$to http://$1;
        proxy_pass \$to;
        proxy_http_version 1.1;
        proxy_set_header Host \$host;
        # Not added to what the visitor sends: here is where the real address is known.
        proxy_set_header X-Forwarded-For \$remote_addr;
        proxy_set_header X-Forwarded-Proto https;
        proxy_read_timeout 120s;
NGINX
}

has_certificate() { [ -e "$live/$1/fullchain.pem" ] && [ -e "$live/$1/privkey.pem" ]; }

# site <address> <what it serves>
site() {
  if has_certificate "$1"; then rest="return 301 https://$1\$request_uri;"; else rest="return 503;"; fi
  cat <<NGINX

server {
    listen 80;
    server_name $1;
    location /.well-known/acme-challenge/ { root /var/www/acme; }
    location / { $rest }
}
NGINX
  has_certificate "$1" || return 0
  cat <<NGINX
server {
    listen 443 ssl;
    http2 on;
    server_name $1;
    ssl_certificate $live/$1/fullchain.pem;
    ssl_certificate_key $live/$1/privkey.pem;
    access_log /var/log/nginx/access.log combined if=\$loqzen_log;
    add_header Strict-Transport-Security "max-age=2592000" always;
    client_max_body_size 30m;
NGINX
  case "$2" in
    app)
      echo "    location / {"; pass web:80; echo "    }"
      echo "    # For the alarms: the API is up and reaches its database."
      echo "    location = /health {"; pass api:80/health/ready; echo "    }" ;;
    api)
      echo "    location /api/ {"; pass api:80; echo "    }"
      echo "    location = /health {"; pass api:80; echo "    }"
      echo "    location / { return 404; }" ;;
    tag)
      echo "    location /t/ {"; pass api:80; echo "    }"
      echo "    location /.well-known/ {"; pass api:80; echo "    }"
      echo "    location / { return 302 https://$APP_HOST/; }" ;;
    mcp)
      echo "    location / {"; pass mcp:8080; echo "    }" ;;
    old)
      echo "    location / { return 302 https://$APP_HOST\$request_uri; }" ;;
  esac
  echo "}"
}

render() {
  top
  site "$APP_HOST" app
  for host in $API_HOSTS; do site "$host" api; done
  for host in $OLD_APP_HOSTS; do site "$host" old; done
  [ -z "$TAG_HOST" ] || site "$TAG_HOST" tag
  [ -z "$MCP_HOST" ] || site "$MCP_HOST" mcp
}

certificates() { cat "$live"/*/fullchain.pem 2>/dev/null | cksum; }

used=$(certificates)
render > "$out"
# With a damaged certificate nginx would not start, and Certbot needs it to get a good one.
nginx -t || { all=$live; live=/nothing; render > "$out"; live=$all; }

(
  while sleep 30; do
    now=$(certificates)
    [ "$now" = "$used" ] && continue
    cp "$out" /tmp/previous.conf
    render > "$out"
    if nginx -t; then nginx -s reload; used=$now; else cp /tmp/previous.conf "$out"; fi
  done
) &
