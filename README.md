> [!NOTE]
> The Battle Library used to load army data from the community BSData
> repositories. That source has been shut down, so the app no longer ships or
> fetches any army data. Lists are now freeform: write in your own units, the
> way you would on paper.

# The Battle Library

An open-source companion app for tabletop wargames: write army lists tied to
your account, add friends, track games (including live, round-by-round
multiplayer sessions), and keep a public or private profile. Every list
belongs to a game system: **Warhammer 40,000**, **Kill Team**, and **Other**
come built in, and the instance admin can edit them or add more.

It is self-hosted: run it on your own server with Docker Compose (see
[Self-hosting](#self-hosting)).

> **Unofficial.** The Battle Library is a non-commercial fan project. It is not
> affiliated with, endorsed by, or sponsored by Games Workshop. Warhammer
> 40,000, Kill Team, and all associated names and marks are trademarks of Games
> Workshop Limited, used here without permission and with no challenge to
> their status intended.

## Features

- **Freeform lists:** like a paper list. Each unit has a name plus optional
  models, points, wargear, enhancements (each with its own points and, if you
  like, its text for reference), and notes.
  Nothing is required and nothing is checked against game rules; points simply
  add up to a running total.
- **Typed datasheets:** a unit can also carry its datasheet as you type it:
  stat lines (named when models have their own profile), weapons
  with their stats and abilities, abilities with full text, and keywords. Save a unit as a preset to type it once and reuse it.
- **Game systems:** the admin defines each system's unit stat line, weapon
  types and their columns, battle sizes, round phases and count, and field
  names (for example, Kill Team says "Operative" instead of "Unit"). The unit
  editor and live games follow the list's system.
- **Detachments:** a list takes one or more detachments, each with its own
  points (added to the list's total) and its rules typed in for reference.
  Live games copy them with the units.
- **List extras:** named sections (for allies or anything else), a warlord
  marker, attaching one unit to another, units embarked in transports (a
  leader rides with the unit it leads), reusable unit presets, a printable
  play view, and plain-text export.
- **Print sheets:** print a list on Letter or A4 as an army roster, datasheet
  cards and a rules reference, each sized to fit its pages, in plain black and
  white. The reference sheet comes from a rules pack: your own notes on an
  army's rules, stratagems and turn reminders, reused by every list of that
  game system and filtered to each list's detachments. Unit abilities tagged
  with a phase join its turn checklist.
- **Friends and profiles:** username search, friend requests, public or private
  profiles.
- **Game tracking:** log a finished game, or run a live session with
  real-time scoring (each player's own mission, with primary points optionally
  split into scoring lines), CP per turn, kills, a choice of who goes first, and
  optional phase-by-phase rounds, then review your
  history and win rate. Invite friends, or add guests and run the whole game
  from one device. Lists are optional: units can be typed in as play happens.
- **AI assistant access (MCP):** connect Claude or another MCP client to read
  your lists, games, and stats. You can also let it edit your lists, for example
  to type in units from photos of datasheets. Approved by you over OAuth, unable
  to delete anything, and revocable from your profile. A list an assistant has
  been shown is marked "AI read" for good, and one it has changed "AI edited".
  Instance admins can turn all of this off.
- **Mobile first:** designed for a phone at the table, with five color themes.
- **Installable:** a Progressive Web App. Saving lists and games needs a
  connection.

## Screenshots

See [portfolio.md](portfolio.md) for a screenshot tour of lists, live games,
history, friends, and themes.

## Stack

- **API:** ASP.NET Core (.NET 10) minimal APIs, EF Core, PostgreSQL, SignalR
- **UI:** React 19 + TypeScript (Vite)
- **Hosting:** a single Docker image (API serving the UI) on GitHub Container
  Registry, run with Docker Compose alongside PostgreSQL

## Self-hosting

The app ships as one image, `ghcr.io/samohrenberg/battlelibrary`, built for
`linux/amd64` and `linux/arm64`. The API serves the UI from the same origin,
and database migrations run on startup.

**1. Get the compose file and settings template** into an empty folder:

```bash
mkdir battle-library && cd battle-library
curl -fsSLO https://raw.githubusercontent.com/SamOhrenberg/BattleLibrary/main/deploy/docker-compose.yml
curl -fsSL -o .env https://raw.githubusercontent.com/SamOhrenberg/BattleLibrary/main/deploy/.env.example
```

**2. Fill in `.env`.** `POSTGRES_PASSWORD` and `JWT_KEY` are required:

```bash
openssl rand -hex 24   # POSTGRES_PASSWORD
openssl rand -hex 32   # JWT_KEY
```

**3. Start it:**

```bash
docker compose up -d
```

The app is at `http://<host>:8080` (change `HTTP_PORT` to move it). The first
account created becomes the admin; registration is invite-only after that,
and the admin panel on the Profile page can open it or create invites. The
same panel edits game systems.

See the [self-hosting guide](docs/self-hosting.md) for reverse proxy setup
(Nginx Proxy Manager, Caddy, nginx), backups and restores, upgrades, and
optional settings.

**Updating:** `docker compose pull && docker compose up -d`. `latest` follows
`main`; set `BATTLE_LIBRARY_VERSION` to a release such as `1.2.0` to pin one.

**Backups:** all data lives in PostgreSQL, in the `pgdata` volume:

```bash
docker compose exec db pg_dump -U battlelibrary battlelibrary > backup.sql
```

**HTTPS and reverse proxies.** Put the app behind Caddy, Traefik, or nginx for
TLS, and serve it at the root of its own (sub)domain; a path prefix like
`/battle-library/` is not supported. The app trusts `X-Forwarded-For` and
`X-Forwarded-Proto`, so pass the original `Host` header through. If the proxy
cannot, set `PUBLIC_URL`. HTTPS is needed for installing the app as a PWA and
for connecting MCP clients from other machines.

| `.env` setting | Purpose |
|---|---|
| `POSTGRES_PASSWORD` | Required. Database password, letters and digits only |
| `JWT_KEY` | Required. Token signing key, 32+ characters; changing it signs everyone out |
| `HTTP_PORT` | Host port, default `8080` |
| `BATTLE_LIBRARY_VERSION` | Image tag, default `latest` |
| `ADMIN_EMAIL` | Optional. An email that can always register and becomes admin |
| `PUBLIC_URL` | Optional. Public base URL when a proxy hides the scheme or host |
| `AXIOM_TOKEN` | Optional. Ships logs to Axiom |

In-app feedback is off on self-hosted instances unless `Feedback__GitHubToken`
and `Feedback__Repository` are added to the `app` service's environment.

### Building the image

`.github/workflows/publish-image.yml` builds and pushes the image on every push
to `main` and on `v*` tags (`v1.2.3` also publishes `1.2.3` and `1.2`). To
build it yourself from the repository root:

```bash
docker build -t battlelibrary .
```

## Repository layout

```
BackEnd/
  BattleLibrary.slnx
  src/BattleLibrary.Domain/          entities, no framework dependencies
  src/BattleLibrary.Infrastructure/  EF Core, migrations
  src/BattleLibrary.Api/             endpoints, auth, SignalR hub
  tests/BattleLibrary.Tests/         xUnit v3 tests
FrontEnd/                            Vite + React + TypeScript app
.github/                             image workflow, issue and PR templates
deploy/                              self-hosting compose file and .env template
Dockerfile                           self-hosted image (API + bundled UI)
docker-compose.yml                   local PostgreSQL for development
```

## Running locally

### Prerequisites

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- [Node.js 20+](https://nodejs.org/) (npm 10+)
- [Docker](https://www.docker.com/) (for the local database)
- The EF Core CLI: `dotnet tool install --global dotnet-ef`

Run each step from the repository root.

**1. Start PostgreSQL** (port 5432, user/password/database all `battlelibrary`):

```bash
docker compose up -d
```

**2. Create the database schema.** Migrations apply automatically in
production, but not in Development.

```bash
cd BackEnd
dotnet ef database update --project src/BattleLibrary.Infrastructure --startup-project src/BattleLibrary.Api
```

**3. Run the API** at http://localhost:5080. The interactive API reference is at
http://localhost:5080/scalar/v1.

```bash
cd BackEnd
dotnet run --project src/BattleLibrary.Api
```

**4. Run the UI** at http://localhost:5173:

```bash
cd FrontEnd
npm install
npm run dev
```

**5. Create an account.** Registration is invite-only by default. The first
account after initial creation is allowed, though, and is made the admin. There is an admin panel on the Profile page can open registration or create
invites for test accounts.

### Running the tests

For the backend, which uses xUnit.

```bash
cd BackEnd
dotnet run --project tests/BattleLibrary.Tests
```

For the UI, `npm run lint` runs oxlint and `npm run build` type-checks and
builds.

## Configuration

Development defaults live in `BackEnd/src/BattleLibrary.Api/appsettings.Development.json`.

Create an `appsettings.json` (gitignored) to override the defaults without modifying the development.json file. 

| Setting | Purpose |
|---|---|
| `ConnectionStrings:Default` | PostgreSQL connection (Npgsql key/value form) |
| `DATABASE_URL` | Alternative `postgresql://` URL, converted automatically |
| `Cors:AllowedOrigins` | Array of browser origins allowed to call the API (only needed when the UI runs on another origin, as in development) |
| `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience` | Token signing and validation. Use a long random key in production. |
| `Admin:SeedEmails` | Emails that may always register and become site admins |
| `Axiom:Token`, `Axiom:Dataset` | Optional log shipping to Axiom; console logging only when unset |
| `OAuth:FrontendUrl` | UI base URL where MCP clients are sent to approve access (with trailing slash); defaults to the request's origin when the UI is bundled |
| `OAuth:PublicUrl` | Optional public API base URL for OAuth metadata; defaults to the request's scheme and host |
| `OAuth:AccessTokenMinutes`, `OAuth:RefreshTokenDays` | MCP token lifetimes, default 60 minutes and 30 days |
| `Mcp:Enabled` | `false` turns off MCP, its OAuth endpoints and every mention of AI assistants in the UI, whatever the admin switch says (default `true`; `MCP_ENABLED` in the compose file) |

The UI reads one build-time variable (see `FrontEnd/.env.example`):

- `VITE_API_BASE_URL`: base URL of the API, no trailing slash. Empty means the
  same origin, which is how the Docker image builds it.

### MCP server

The API serves a [Model Context Protocol](https://modelcontextprotocol.io/)
endpoint at `/mcp` (Streamable HTTP). Add it to an MCP client as a remote
server, for example in Claude as a custom connector with the URL
`https://<your-host>/mcp`, or locally with
`claude mcp add --transport http battle-library http://localhost:5173/mcp`.

The client discovers sign-in through OAuth 2.1 metadata
(`/.well-known/oauth-protected-resource/mcp` and
`/.well-known/oauth-authorization-server`), registers itself, and sends you to
the UI to approve access. Every connection can read; editing is a separate
opt-in on the consent screen, off by default. Tokens only work on `/mcp`, and
disconnecting an app under Profile > Connected apps cuts it off immediately.

Tools: `get_my_account`, `list_army_lists`, `get_army_list`,
`list_game_systems`, `list_games`, `get_game`, `get_game_stats`,
`list_live_games`, `get_live_game`, `list_friends`, `get_player_profile`,
`search_players`, `list_rules_packs`, `get_rules_pack`. Connections allowed to
edit also get `create_army_list`, `update_army_list`, `set_detachment`,
`add_unit`, `update_unit`, `set_stat_line`, `set_warlord`, `attach_unit`,
`embark_unit`, `save_preset`, `create_rules_pack`, `update_rules_pack`,
`set_pack_rule`, `set_stratagem` and `use_rules_pack`.
No tool deletes anything. All
tools follow the same ownership, visibility and text-length rules as the app.
Every list a tool shows, in full or as a summary (`list_army_lists`,
`get_army_list`, `get_player_profile`, or a live game whose units came from
it), is marked "AI read", even when it belongs to another player. Any change
made through MCP marks the list "AI edited" (and "AI read"). Neither mark is
ever cleared, and a duplicated list keeps them.

The admin can switch MCP off under Profile > Admin, and `Mcp:Enabled=false`
forces it off for the whole server. While it is off, `/mcp` and the OAuth
endpoints return 404 and the UI hides Connected apps and the "AI read" and "AI
edited" marks.
Existing connections are kept and work again when it is turned back on.

## Game content

The app contains no Games Workshop rules or army data, and does not fetch any.
Everything in a list, datasheets included, is typed in by its owner, and
nothing is validated against game rules. Game systems hold only layout:
column names, weapon types, battle sizes, phase names, and labels.

Earlier versions read army data at runtime from the community
[`BSData`](https://github.com/BSData) repositories. That source has been shut
down, and all code that read it has been removed. Thanks to everyone who
maintained it.

## Contributing

Bug reports, ideas, and pull requests are welcome. Read
[CONTRIBUTING.md](CONTRIBUTING.md) first; it covers the workflow, code
conventions, and the data rules every change has to follow.

## AI assistance disclaimer

I do use [Claude Code](https://claude.com/claude-code) for assistance with developing this project. This includes the following uses:

* Assistance parsing / searching large files (BSData, in particular)
* Assistance with front-end development
  * I am normally more of a backend developer
* Generating boilerplate / common code patterns that I can update
* Rough drafts for documentation / prose

I do this for two reasons:
1. To practice with tools that are becoming industry standard
   * At the end of the day, while this is a hobby project for something I want to use, it is also meant to be a part of my public portfolio for potential job seeking
2. To speed up development
   * I work a full time job, contract-based gigs, am married, have a toddler, am studying for certificates, maintain creative hobbies with friends. This is a tool I've wanted to build for a long time, but I was barely making any headway on it until I opened myself up to using Claude Code for help. You can look at the commit history and see this has been something that has been slowly growing over the last few months, and it is something I have killed and restarted multiple times over the past year. 

My goal is to get all the benefits of hand-written code in a more timely manner without it feeling like, as the internet would say, AI-vibe-coded-slop. However, many people do not want to use any tool that AI touches, so I wanted to provide an upfront disclaimer on its usage. 

**ALL CHANGES ARE REVIEWED AND TESTED BY MYSELF BEFORE THEY ARE EVER COMMITTED**

## License

The source code is [MIT](LICENSE) licensed. The license covers this project's
code only, not BSData files or any Games Workshop content.
