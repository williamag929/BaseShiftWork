# The server

One Linux server runs everything with Docker: PostgreSQL, the API, the web, nginx and Certbot. Only nginx is open to the internet.

| Address | Goes to |
|---|---|
| `https://app.loqzen.com` | the web |
| `https://app.loqzen.com/api` | the API |
| `https://app.loqzen.com/health` | 200 when the API is up and reaches its database |
| `API_HOSTS` | the API, for phone and kiosk apps that were built with an older address |
| `OLD_APP_HOSTS` | sends people to `app.loqzen.com` |
| `TAG_HOST` | the links of the NFC tags |
| `MCP_HOST` | the MCP server, for the assistant of the web. The web calls `mcp.loqzen.com` |

## 1. In AWS

1. An EC2 with **Ubuntu 24.04**, 4 GB of memory or more (`t3.medium`), 40 GB of disk (gp3, encrypted).
2. Security group: ports **80 and 443** open to everybody. Nothing else, not even 22: use Session Manager.
3. A role for the server with the policy `AmazonSSMManagedInstanceCore`.
4. An Elastic IP.
5. Paste `server/setup.sh` in "User data". It installs Docker, limits the logs, adds swap, and downloads the code to `/opt/loqzen`.

Enter with *EC2, Connect, Session Manager*, then `sudo -i` and `cd /opt/loqzen`. The script takes a few minutes and ends with `Ready.` in `/var/log/cloud-init-output.log`. If it stopped with an error, run it again: `bash /opt/loqzen/server/setup.sh`, or paste it.

## 2. DNS

In the DNS of `loqzen.com`, `A` records for `app`, `t` and `mcp` with the Elastic IP. Do not move the older addresses yet: people use them until the day of the change.

## 3. `.env`

Copy `.env.example` to `.env`, run `chmod 600 .env`, and fill it. `POSTGRES_PASSWORD` and the password inside `DB_CONNECTION_STRING` are the same. Change the lines that are already there, and add the others:

```
COMPOSE_FILE=docker-compose.yml:server/docker-compose.yml
CERT_EMAIL=...                   # the contact of the account in Let's Encrypt
APP_HOST=app.loqzen.com
TAG_HOST=t.loqzen.com
MCP_HOST=mcp.loqzen.com
APP_BASE_URL=https://app.loqzen.com
ASPNETCORE_ENVIRONMENT=Production
```

`API_HOSTS` and `OLD_APP_HOSTS` hold addresses separated by spaces. Leave them empty until their DNS points here.

Optional, all empty by default:

```
ERROR_REPORTS_EMAIL=...          # gets an email when the phone or kiosk app reports a new error
APP_MOBILE_ANDROID_MINIMUM=      # older versions of the phone app must update before going on
APP_MOBILE_ANDROID_LATEST=       # older versions see a notice
APP_MOBILE_ANDROID_STORE_URL=    # https link of the store
```

The same three exist for `APP_MOBILE_IOS_`, `APP_KIOSK_ANDROID_` and `APP_KIOSK_IOS_`. A kiosk never stops people from punching: below the minimum it only shows a notice. Set a minimum only after that version is in the store.

## 4. Start

First the certificates. This does not start the API, so it can be done days before:

```bash
docker compose up -d proxy certbot
docker compose logs -f certbot      # "Successfully received certificate", one for each address
```

Then, with data from SQL Server, follow `Docs/POSTGRES_DATA_COPY.md`: the data goes in before the API starts. Without it:

```bash
docker compose up -d --build
curl https://app.loqzen.com/health  # Healthy
```

An address without a certificate answers 503. Certbot tries again every 15 minutes, or at once with `docker compose restart certbot`. Certbot checks twice a day and renews a month before they expire; nginx picks up the new ones without stopping.

To practice without spending the weekly limit of Let's Encrypt, put `CERTBOT_ARGS=--staging` in `.env`. Browsers will not trust those certificates. To change to the real ones, remove that line and:

```bash
docker compose rm -sf certbot proxy
docker volume rm shiftwork_certificates
docker compose up -d
```

## Moving the older addresses

They stop for some minutes: from when their DNS changes until their certificate arrives. The day before, lower the TTL of their records to 5 minutes.

On the day of the change, after the data was copied:

1. Point their DNS to the Elastic IP, and wait until `dig +short api.joblogsmart.com` answers it.
2. In `.env`: `API_HOSTS=api.joblogsmart.com endpoint.shift-clock.com` and `OLD_APP_HOSTS=app.joblogsmart.com app.shift-clock.com`.
3. `docker compose up -d`. If a certificate does not arrive, `docker compose restart certbot`.

Keep `API_HOSTS` until no phone or tablet uses an app with an older address.

## On a server that already has nginx

The proxy needs ports 80 and 443. Before the first `docker compose up`, stop the old ones: `systemctl disable --now nginx certbot.timer`. All the addresses of that server stop until they have a new certificate, so a new server is better.

## Day to day

| To | Do |
|---|---|
| Publish a new version | `git pull && docker compose up -d --build && docker image prune -f && docker builder prune -f --filter until=168h` |
| Apply a change in the `server` folder | `docker compose up -d --force-recreate proxy certbot` |
| See what is running | `docker compose ps` |
| Read the logs | `docker compose logs --tail 100 api` |
| See Grafana | From your computer: `aws ssm start-session --target <instance> --document-name AWS-StartPortForwardingSession --parameters portNumber=3000,localPortNumber=3000`, then `http://localhost:3000` |

The Deploy workflow of GitHub enters by SSH, so it does not reach this server. Leave it off and publish by hand.

After a restart of the server everything starts again alone.

Nobody is told yet when a certificate does not renew. Check once a month with `docker compose exec certbot certbot certificates`, or use a service that watches `https://app.loqzen.com/health`.

## If an address does not work

| What you see | Look at |
|---|---|
| 503 | There is no certificate yet. `docker compose logs certbot`. The usual reasons: the DNS does not point here, or port 80 is closed |
| Connection closed without an answer | The address is not in `.env` |
| 502 | `docker compose ps`: the API or the web is not running |
