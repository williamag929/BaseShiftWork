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

`server/aws.yml` describes everything, and `server/aws.sh` creates it: the server with its fixed address, the role with only the permissions it needs, the secret, the bucket of the backups, the logs and the alarms. Read `server/aws.yml` before running it.

1. The branch that the server will use (`main`) must already have the `server` folder.
2. Open CloudShell in the region of the buckets, and:

   ```bash
   git clone https://github.com/williamag929/BaseShiftWork.git && cd BaseShiftWork
   bash server/aws.sh <email for the alarms> <documents bucket> <photos bucket>
   ```

3. Confirm the email that AWS sends. Without that no alarm arrives. `loqzen-down` and `loqzen-no-backup` ring until Loqzen is running.
4. The server prepares itself in about 5 minutes. Enter with *EC2, Connect, Session Manager*, then `sudo -i`. `/var/log/cloud-init-output.log` ends with `Ready.` If it stopped with an error, run `bash /root/setup.sh` again.

There is no port 22 and no key file.

## 2. DNS

In the DNS of `loqzen.com`, `A` records for `app`, `t` and `mcp` with the address that `aws.sh` printed. Do not move the older addresses yet: people use them until the day of the change.

## 3. Settings and keys

- **Keys** are in Secrets Manager, in `loqzen/production`. `aws.sh` already made the ones nobody has to choose. Fill the others in the console: email, Firebase, Stripe, weather. Any variable of `.env.example` can go there.
- **Settings that are not secret** are in `/opt/loqzen/.env`. Fill the empty ones: Firebase project, the email server, the Stripe prices.
- There are no AWS keys anywhere. The server and the API use the role.

In the server use `loqzen` instead of `docker compose`: it is `docker compose` with the keys. After a change in either place, `loqzen up -d`.

Docker keeps the settings of each container on the disk of the server, which is encrypted and only root can read. That is how everything starts again alone after a restart.

## 4. Start

First the certificates. This does not start the API, so it can be done days before:

```bash
loqzen up -d proxy certbot
loqzen logs -f certbot      # "Successfully received certificate", one for each address
```

Then, with data from SQL Server, follow `Docs/POSTGRES_DATA_COPY.md`: the data goes in before the API starts. Without it:

```bash
loqzen up -d --build
curl https://app.loqzen.com/health  # Healthy
```

An address without a certificate answers 503. Certbot tries again every 15 minutes, or at once with `loqzen restart certbot`. Certbot checks twice a day and renews a month before they expire; nginx picks up the new ones without stopping.

To practice without spending the weekly limit of Let's Encrypt, put `CERTBOT_ARGS=--staging` in `.env`. Browsers will not trust those certificates. To change to the real ones, remove that line and:

```bash
loqzen rm -sf certbot proxy
docker volume rm shiftwork_certificates
loqzen up -d
```

## Moving the older addresses

They stop for some minutes: from when their DNS changes until their certificate arrives. The day before, lower the TTL of their records to 5 minutes.

On the day of the change, after the data was copied:

1. Point their DNS to the Elastic IP, and wait until `dig +short api.joblogsmart.com` answers it.
2. In `.env`: `API_HOSTS=api.joblogsmart.com endpoint.shift-clock.com` and `OLD_APP_HOSTS=app.joblogsmart.com app.shift-clock.com`.
3. `loqzen up -d`. If a certificate does not arrive, `loqzen restart certbot`.

Keep `API_HOSTS` until no phone or tablet uses an app with an older address.

## On a server that already has nginx

The proxy needs ports 80 and 443. Before the first `loqzen up`, stop the old ones: `systemctl disable --now nginx certbot.timer`. All the addresses of that server stop until they have a new certificate, so a new server is better.

## Day to day

| To | Do |
|---|---|
| Publish a new version | `bash /opt/loqzen/server/publish.sh` |
| Change a key or a setting | Change it, and `loqzen up -d` |
| Apply a change of `server/aws.yml` | In CloudShell, `git pull && bash server/aws.sh` |
| Read the logs of 30 days | CloudWatch, Logs, `loqzen` |
| See what is running | `loqzen ps` |
| Read the logs | `loqzen logs --tail 100 api` |
| See Grafana | From your computer: `aws ssm start-session --target <instance> --document-name AWS-StartPortForwardingSession --parameters portNumber=3000,localPortNumber=3000`, then `http://localhost:3000` |

After a restart of the server everything starts again alone.

The Deploy workflow of GitHub enters by SSH, so it does not reach this server. `aws.yml` already has a role for GitHub that can only run `publish.sh`, and only from the published branch. Until the workflow uses it, publish by hand.

## Backups

Every night at 08:15 UTC, `server/backup.sh` copies the database to S3, downloads that copy and restores it apart. Only then it counts as good. They stay 35 days, and the first one of each month 400 days. The server can add backups and cannot delete them.

| To | Do |
|---|---|
| Make one now | `systemctl start loqzen-backup; journalctl -u loqzen-backup -n 5` |
| See them | `. /etc/loqzen.env; aws s3 ls s3://$BACKUP_BUCKET/daily/` |
| Go back to the last one | `bash /opt/loqzen/server/restore.sh` |
| Go back to another one | `bash /opt/loqzen/server/restore.sh daily/2026-12-24_0815.dump` |

A restore keeps the database that was there, with another name, until somebody deletes it.

## Alarms

They arrive by email.

| Alarm | When |
|---|---|
| `loqzen-down` | Loqzen does not answer for 10 minutes, or the server is off |
| `loqzen-no-backup` | 26 hours without a good backup |
| `loqzen-certificate` | A certificate ends in less than 14 days |
| `loqzen-disk` | The disk is more than 85% full |
| `loqzen-memory` | The memory is more than 90% used for half an hour |
| `loqzen-recover` | The machine of AWS failed. AWS moves the server alone |

`loqzen-down` looks from inside the server. It does not see a wrong DNS or a closed port 443.

## If something is wrong

| What you see | Look at |
|---|---|
| 503 | There is no certificate yet. `loqzen logs certbot`. The usual reasons: the DNS does not point here, or port 80 is closed |
| Connection closed without an answer | The address is not in `.env` |
| 502 | `loqzen ps`: the API or the web is not running |
