# Copy the SQL Server data to PostgreSQL

`ShiftWork.DataCopy` moves everything once. It only reads the old database, and nobody can write in it while it runs. It saves the new one only after reading it again and finding the same: every row, the links between tables, and the hours of every person. If anything is different, no data is copied.

Practice first with a copy of the database, and write down how long it takes.

## Before

1. Turn off the Deploy workflow in GitHub (Actions, Deploy, Disable workflow), and do not push to `main` until the copy ends. A deploy in the middle starts the new API on an empty database.
2. Make a backup of the old database.
3. The old database must be at the last SQL Server version of the schema. If it is not, the tool says so. Start that version of the API once.

## Copy

1. **In the old server**, stop the system. From here nobody can clock in:

   ```bash
   docker compose stop api web
   ```

2. Give the tool the address of the old database.

   **On the server of `Docs/SERVER.md`**, add `SOURCE_SQLSERVER` to the secret `loqzen/production`. Nothing else is missing. The old SQL Server must accept connections from this server: in its firewall, or in its security group, open port 1433 only for the address that `aws.sh` printed.

   **On another machine**, change `.env`:

   ```
   POSTGRES_PASSWORD=...
   DB_CONNECTION_STRING=Host=postgres;Database=loqzen;Username=loqzen;Password=...
   SOURCE_SQLSERVER=...the old DB_CONNECTION_STRING...
   ```

   The tool runs inside a container, where `localhost` is the container itself. For a SQL Server on the same machine use `host.docker.internal`, or the name of its container if it is on the same Docker network.

3. Copy, and start the new system. On another machine, `docker compose` instead of `loqzen`:

   ```bash
   cd /opt/loqzen
   # The tool only knows the last SQL Server schema, so it is built from the version of that day.
   git worktree add ../loqzen-copy c4b93e9
   (cd ../loqzen-copy && docker build -f ShiftWork.DataCopy/Dockerfile -t shiftwork/copy:local .)
   loqzen --profile copy run --rm copy    # starts PostgreSQL too
   loqzen up -d --build
   ```

The new API brings the copied data to its own version when it starts. Do not start it before the copy. It writes the permissions, and the tool refuses a database that has data.

The tool ends with `Copied.` and the number of rows. `NOT COPIED` lines name old columns and tables that the code does not use.

## If the tool refuses

| It says | Do this |
|---|---|
| The new database already has data | Only if that data is not needed: `docker compose rm -sf api postgres`, `docker volume rm shiftwork_postgres-data`, and copy again |
| The old database does not have ... | The tool was built from a newer version. Build it from `c4b93e9`, as above |
| It cannot connect, or the connection times out | The firewall or the security group of the old SQL Server does not let this server in |
| A command times out, or a deadlock | Something still uses the old database. Stop it, and copy again |
| rows point at ... that do not exist | Fix those rows in the old database |

## After

- Sign in, open the timesheets of the last pay period, and compare the totals with the ones from before.
- Remove `SOURCE_SQLSERVER` from `.env` or from the secret. Leave the Deploy workflow off if the new server is another one: it enters by SSH, and `Docs/SERVER.md` says how to publish there.
- Keep the old database, without changes, until the first backup of the new one was restored and checked.

## To go back

The old database was not changed. Put back the old `.env` and the previous version of the code. What people did in the new system after the change is not in the old database.
