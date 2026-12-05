# Self-hosting guide

The [README](../README.md#self-hosting) gets an instance running in three
steps. This guide covers the rest: putting it behind HTTPS, keeping it safe,
backing it up, and upgrading.

The Battle Library ships as one image, `ghcr.io/samohrenberg/battlelibrary`,
for `linux/amd64` and `linux/arm64`. The API serves the UI from the same
origin, and database migrations run when the container starts. It needs
PostgreSQL 17 (16 also works) and about 100 to 150 MB of memory.

## First run

1. Start the stack and open the app.
2. **Create your account first.** The first account on a fresh database
   becomes the admin. After that, registration is invite-only.
3. On the Profile page, the **Admin** section lets you:
   - open or close sign-ups;
   - turn AI assistant access (MCP) on or off;
   - create invites, either bound to an email or as a shareable link;
   - edit **game systems**.

Game systems come seeded with Warhammer 40,000, Kill Team, and Other. Each one
defines layout only:

- the unit stat line;
- weapon types and their columns;
- battle sizes and their points caps;
- whether games use points;
- round phases and count;
- labels such as "Operative" for "Unit".

Edit them or add your own. A system that any list or game uses can't be
deleted, and Other is the fallback that always stays.

`ADMIN_EMAIL` in `.env` is optional. An account with that email can always
register and is made admin, which helps if you lose the first account.

## HTTPS and reverse proxies

Serve the app at the root of its own domain or subdomain, such as
`battle.example.com`. A path prefix like `example.com/battle-library/` is not
supported. HTTPS is needed to install the app on a phone and to connect MCP
clients from other machines.

Whatever proxy you use, it must:

- **Proxy WebSockets.** Live games sync over SignalR on `/hubs`. Without
  WebSockets, a game still works on one device, but other players' screens
  don't update.
- **Forward `X-Forwarded-Proto` and `X-Forwarded-For`, and pass the original
  `Host` header.** The app trusts these headers from any proxy, so don't
  publish its port to the internet directly.
- **Point at the container's port, `8080`**, when the proxy reaches the
  container by name over a Docker network. `HTTP_PORT` is only the port on the
  host.

If the proxy can't pass the original host and scheme, set `PUBLIC_URL` to the
public address (for example `https://battle.example.com`, no trailing slash).
MCP sign-in links are built from it.

### Nginx Proxy Manager

1. Put Nginx Proxy Manager and the app on the same Docker network.
2. Add a proxy host:
   - **Scheme:** `http`
   - **Forward Hostname / IP:** the app's container name
   - **Forward Port:** `8080`
   - **Websockets Support:** on
3. On the **SSL** tab, request a certificate and turn on **Force SSL**.

A 502 Bad Gateway almost always means the forward port is the host port
instead of `8080`, or the two containers aren't on the same network. This
tests the connection from inside the proxy:

```bash
docker exec <npm-container> curl -s -o /dev/null -w "%{http_code}\n" http://<app-container>:8080/
```

### Caddy

Caddy proxies WebSockets and sets the forwarded headers by default:

```
battle.example.com {
    reverse_proxy battle-library:8080
}
```

### nginx

```nginx
server {
    listen 443 ssl;
    server_name battle.example.com;
    # ssl_certificate ...; ssl_certificate_key ...;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 1h;
    }
}
```

Once the proxy works, you can remove the `ports:` mapping from the `app`
service so the app is only reachable through the proxy.

## Running it locked down

The bundled compose file already runs the app with these restrictions:

- a read-only filesystem;
- no Linux capabilities;
- no privilege escalation;
- a small `/tmp`;
- a database network that has no route in or out.

The image runs as a non-root user and writes nothing to disk; all data lives
in PostgreSQL.

To add the app to a compose file you already have, copy both services and
keep these settings:

```yaml
  battle-library:
    image: ghcr.io/samohrenberg/battlelibrary:latest
    restart: unless-stopped
    read_only: true
    security_opt:
      - no-new-privileges:true
    cap_drop:
      - ALL
    tmpfs:
      - /tmp:size=64m,mode=1777
    mem_limit: 384m
```

## Backups

Everything lives in PostgreSQL. Back it up with `pg_dump`:

```bash
docker compose exec -T db pg_dump -U battlelibrary battlelibrary > battle-library-$(date +%F).sql
```

Run it on a schedule (cron, or Task Scheduler on Windows) and keep copies
off the machine.

To restore, stop the app so nothing writes, clear the current data, and load
the backup:

```bash
docker compose stop app
docker compose exec -T db psql -U battlelibrary -d battlelibrary -c "DROP SCHEMA public CASCADE; CREATE SCHEMA public;"
docker compose exec -T db psql -U battlelibrary -d battlelibrary -v ON_ERROR_STOP=1 < battle-library-2026-12-04.sql
docker compose start app
```

The second command deletes everything in the database, so check that the
backup file is the one you want first.

## Upgrading

```bash
docker compose exec -T db pg_dump -U battlelibrary battlelibrary > before-upgrade.sql
docker compose pull
docker compose up -d
docker compose logs -f app
```

New migrations apply on startup. **Migrations only run forward**, so to roll
back, start the previous image tag against the backup taken before the
upgrade. Skipping versions is fine; every migration in between runs in order.

On a fresh database, the first startup logs one `ERR` line for
`SELECT ... FROM "__EFMigrationsHistory"`. This is the migration runner checking
for its own table before it creates it, and it is harmless.

## Optional settings

| Setting | Purpose |
|---|---|
| `AXIOM_TOKEN` in `.env` | Ships logs to Axiom; otherwise logs go to the container console |
| `MCP_ENABLED` in `.env` | `false` turns off AI assistant access (MCP) and hides it in the app, overriding the admin switch. Default `true` |
| `Feedback__GitHubToken` | Turns on in-app feedback, filed as GitHub issues. Use a fine-grained token with Issues read/write on one repository |
| `Feedback__Repository` | `owner/name` of the repository that receives that feedback. **Set it to your own repository**; the default is the upstream project |

The two `Feedback__` settings go in the `app` service's `environment:` block.
Without a token, the feedback button says feedback is off.

## Connecting an AI assistant (MCP)

Each user can connect an MCP client, such as Claude, to read their own lists,
games, and stats, and optionally to add and edit units in their lists:

- **URL:** `https://<your-domain>/mcp`
- **Sign-in:** the client registers itself, then sends the user to the app to
  approve access. Reading is always included; editing lists is a separate
  checkbox, off by default. No tool can delete anything.
- **Disconnecting:** Profile > Connected apps cuts a client off immediately.
- **AI read and AI edited:** a list shown to an assistant through MCP is marked
  "AI read" for good, and a list changed through MCP "AI edited".
- **Turning it off:** the admin switch under Profile > Admin, or
  `MCP_ENABLED=false` in `.env` to force it off. While it is off, the MCP and
  OAuth endpoints return 404 and the app shows no trace of AI assistants.
  Connections are kept and work again if it is turned back on.

The endpoint needs HTTPS and the correct public address (see `PUBLIC_URL`
above).

## Health checks

- `GET /api/health` answers when the app is up.
- `GET /api/health/db` also checks the database connection.

Point an uptime monitor at either one.
