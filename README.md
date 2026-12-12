# Gleanvolt MCP

An [MCP](https://modelcontextprotocol.io) server that puts one [Gleanvolt](https://github.com/mpospisil/gleanvolt)
installation — a hybrid inverter, a home battery, an EV charger and the roof above them — in front of
an LLM as a set of tools.

It is a **client of Gleanvolt's HTTP API and nothing more**. It shares no code with the controller,
holds no control logic, and invents no capability: every tool here is a call the API already answers,
and every action is a button the web UI already has. If this server is running and the controller is
not, nothing works — which is the correct relationship between the two.

## What it exposes

Twelve read tools, always:

| Tool | What it answers |
|---|---|
| `gleanvolt_overview` | What this installation is, and what it is doing right now |
| `gleanvolt_health` | Whether the controller is alive and what it can currently see |
| `gleanvolt_forecast` | The solar forecast the controller is planning from |
| `gleanvolt_vehicle` | What the car last said about itself, and when |
| `gleanvolt_energy_day` | A whole local day, added up |
| `gleanvolt_energy_intervals` | The energy series at recording resolution |
| `gleanvolt_sessions` | Charging sessions in a range |
| `gleanvolt_session` | One session in full |
| `gleanvolt_quote_plan` | **Quote a targeted charge without starting it** |
| `gleanvolt_tariff` | What the grid costs now and ahead, and the price limit: its one value, and whether `fastNoBattery` and `solarGrid` have it on |
| `gleanvolt_tariff_settings` | The stored tariff — the low-tariff periods and the prices — and the providers there are |
| `gleanvolt_grid_prices` | What a kWh bought costs (distribution included) and a kWh sold earns, final and spot, today and tomorrow by default |

Six more only when writes are enabled:

| Tool | What it does |
|---|---|
| `gleanvolt_start` | Start charging in `solar`, `forecasted`, `fastNoBattery` or `solarGrid` |
| `gleanvolt_start_targeted` | Commit to a quoted plan |
| `gleanvolt_stop` | Stop controlled charging |
| `gleanvolt_set_battery_hold` | Arm or release the home battery's discharge hold |
| `gleanvolt_set_price_limit` | Set the price limit, one value for every mode, and turn it on or off for `fastNoBattery` and/or `solarGrid` — only what is passed |
| `gleanvolt_set_tariff` | Change the tariff: the provider, the low-tariff periods, the prices and the spot-import distribution — only what is passed |

The two tariff writes move no hardware themselves, but they change when the charger runs, so they sit
behind the same switch as the four that do. `gleanvolt_set_tariff` reads the stored settings first and
changes only what it was given: the API replaces the prices on every save, so a call that only changed
the weekend would otherwise wipe them. `gleanvolt_set_price_limit` needs no read: since gleanvolt #558 the
price limit is one value for every mode and each mode only turns it on or off, so the tool sends just the
value and the switches it was given, and a mode turned on uses the stored value.

The price limits and the grid prices need Gleanvolt 1.5 (gleanvolt #536–#538). On an older installation
`gleanvolt_tariff` reports the low-tariff-only flags instead, and `gleanvolt_grid_prices` and
`gleanvolt_set_price_limit` answer with the API's 404. `lowTariffOnly` on a targeted charge works on
both; `maxPricePerKwh` only on 1.5.

On a targeted charge, `lowTariffOnly=true` turns the price limit on: the one value, or the tariff's low
price while none is set. A quote's own `maxPricePerKwh` plans with it, and starting with it replaces the
value for every mode, so to plan under a different price, set it with `gleanvolt_set_price_limit` first
and quote and start with `lowTariffOnly=true`. A Gleanvolt from before gleanvolt #561 quotes with the stored
value instead while one is set, so the two differ there.

`gleanvolt_quote_plan` is the tool the surface is built around. A targeted charge can be priced before
it is committed — how much sun it expects to catch, how much grid it would have to buy and when,
whether the deadline is reachable at all — so the model can put real numbers in front of a person
before a watt is spent. The quote and the start take the same arguments, so what is quoted is what is
committed.

## Running it

You need an installation with the API switched on, and a key.

The key's **name** is not a credential and is never sent — it is what reaches the log and the recorded
charging session as the source of an action, so a key named `claude-mcp` produces *"API (claude-mcp)
started Targeted"* rather than an anonymous write. Give this server its own key rather than sharing
one, or the attribution buys you nothing.

**Running the controller directly**, both halves live in `.env`:

```bash
Api__Enabled=true
Api__Keys__claude-mcp=$(openssl rand -hex 32)
```

**Running it under the shipped `docker-compose.yml`**, the name is fixed in the compose file and only
the secret comes from `.env` — so an out-of-the-box deployment has exactly one key, named `client`:

```yaml
Api__Enabled: ${API_ENABLED:-false}
Api__Keys__client: ${API_KEY:-}
```

```bash
API_ENABLED=true
API_KEY=<the secret>
```

To name a key after this server, add a line to the compose service and give it its own variable:

```yaml
Api__Keys__claude-mcp: ${MCP_API_KEY:-}
```

Either way, `GLEANVOLT_API_KEY` below is the **secret**, never the name.

Then publish this server and register it:

```bash
dotnet publish src/Gleanvolt.Mcp -c Release

claude mcp add gleanvolt \
  -e GLEANVOLT_URL=http://<the installation>:8090 \
  -e GLEANVOLT_API_KEY=<the key> \
  -- /path/to/gleanvolt-mcp/src/Gleanvolt.Mcp/bin/Release/net10.0/linux-x64/publish/Gleanvolt.Mcp
```

Point it at the published binary rather than at `dotnet run`, which re-checks the build every time the
client starts a server.

Two things about that path. It carries a runtime identifier because the build publishes single-file,
and that pins it to one — `linux-x64` above, `osx-arm64` or `win-x64` elsewhere; `dotnet publish`
prints the directory it wrote, so read it there rather than guessing. And it is absolute because the
client launches the server from its own working directory, not from this repository — a relative path
resolves only by luck, and when it does not, the client drops the server without saying why.

| Variable | Required | Meaning |
|---|---|---|
| `GLEANVOLT_URL` | yes | Base address of the installation, e.g. `http://gleanvolt.local:8090` — use the IP if mDNS does not resolve from the client machine |
| `GLEANVOLT_API_KEY` | yes | One of the installation's `Api:Keys` |
| `GLEANVOLT_MCP_ALLOW_WRITES` | no | `true` registers the six control tools. Anything else leaves this server read-only |
| `GLEANVOLT_MCP_TRANSPORT` | no | `stdio` (the default) or `http`. See [Serving it over HTTP](#serving-it-over-http) |
| `GLEANVOLT_MCP_HTTP_URL` | no | HTTP mode only. What to bind, default `http://0.0.0.0:8091` |
| `GLEANVOLT_MCP_HTTP_TOKEN` | no | HTTP mode only. A bearer token every request must present. Unset leaves the endpoint open |
| `GLEANVOLT_MCP_HTTP_TRUST_LOOPBACK` | no | HTTP mode only. `true` lets requests from this machine (127.0.0.1) in without the token, for Home Assistant on the same host. See [One server for Home Assistant and Claude Code](#one-server-for-home-assistant-and-claude-code) |

Missing or malformed configuration **exits at launch** with a message on stderr, rather than starting a
server whose every tool would answer with the same connection error.

`GLEANVOLT_MCP_TRANSPORT` is the one variable that refuses a value it does not recognise, rather than
falling back. `GLEANVOLT_MCP_ALLOW_WRITES` can afford to treat a typo as "no", because that leaves the
hardware alone. A typo here has no safe side to fall on: `htpp` quietly starting a stdio server would
produce a process reading a stdin nobody is writing to, which looks exactly like a hang.

### Two secrets, not one

`GLEANVOLT_API_KEY` and `GLEANVOLT_MCP_HTTP_TOKEN` are both bearer tokens and are both wrong as each
other's value. They guard two different hops:

```
 a client ──(1) Bearer GLEANVOLT_MCP_HTTP_TOKEN──▶ this server ──(2) Bearer GLEANVOLT_API_KEY──▶ the installation :8090
```

| | Who checks it | What it protects |
|---|---|---|
| `GLEANVOLT_MCP_HTTP_TOKEN` | this server, on every request it receives | the MCP endpoint, against whoever else can reach the port |
| `GLEANVOLT_API_KEY` | the installation | the controller's API — and it is the name that lands in the charging session |

**`GLEANVOLT_API_KEY` never leaves this process.** No client sends it and no client needs to know it:
the server attaches it to hop 2 itself. What a client sends is hop 1, and hop 1 exists only if you
configured a token for it.

That last point is the trap. `GLEANVOLT_MCP_HTTP_TOKEN` is optional, and when it is unset **no
authentication middleware is registered at all** — so a client that sends the API key, or any other
string, or no header whatsoever, is let in identically. It looks authenticated and is not. Anyone who
can reach the port has the tools, and the charger too if writes are on.

One command settles which state a running server is in. Send a token you know is wrong: `401` means it
is being enforced, `200` means nothing is checking. Send it from another machine: with
`GLEANVOLT_MCP_HTTP_TRUST_LOOPBACK=true`, a request from the server's own host is let in regardless.

```bash
curl -s -o /dev/null -w '%{http_code}\n' -X POST http://<the host>:8091/mcp \
  -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
  -H 'Authorization: Bearer definitely-wrong' \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"probe","version":"1"}}}'
```

### Writes are opt-in

Four of these tools move real hardware, and two more change when it runs. Left alone, none of the six is registered — the model is not
told they exist, which is a better answer than a tool that always refuses. Enable them deliberately,
per client, and only where a person is watching the conversation.

An MCP client hands a stdio server the environment it was registered with and nothing else, so the
switch belongs on the registration rather than in the shell you type it from:

```bash
claude mcp add gleanvolt \
  -e GLEANVOLT_URL=http://<the installation>:8090 \
  -e GLEANVOLT_API_KEY=<the key> \
  -e GLEANVOLT_MCP_ALLOW_WRITES=true \
  -- <the published binary, exactly as above>
```

A registration is not edited in place: `claude mcp remove gleanvolt` first, then add it again with the
variable. And the tool list is built once, at launch, so the client has to start the server afresh —
changing the variable under a running server changes nothing it has already advertised.

The value is matched against `true`, case-insensitively, and against nothing else. `TRUE` and `True`
count; `1`, `yes` and `on` do not, and anything unset or unrecognised leaves the server read-only.
One spelling rather than a family of them is deliberate: a typo should leave the hardware alone.

Nothing more is needed on the installation. The `Api__Enabled=true` and the key from above are what a
write uses too — this server sends the one key on every call — so the name you gave that key is what
lands in the charging session as the source of the action.

To confirm which mode it came up in, read the server's first line on stderr:

```
Gleanvolt MCP 1.0.0 (31bf347) serving http://gleanvolt.local:8090/ as 18 tools over stdio; writes are ENABLED.
```

Twelve tools and `disabled` means the variable never reached the process. From the client side, `/mcp`
in Claude Code lists the tools it was actually given: the six control tools are there or they are not.

A read-only server also says so in its own words. The `instructions` it sends at initialize name this
variable, so a model asked to start a charge it has no tool for reports what is actually wrong and who
can change it, instead of saying it does not know how.

`gleanvolt_set_battery_hold` does one thing beyond passing the call through: it reads the inverter back
a few seconds after the write and returns what it saw. A 200 means the register was written, not that
the inverter honoured it, and the tool's description tells the model to report the read-back rather
than the acknowledgement.

### Serving it over HTTP

Everything above launches one server per client, over stdin and stdout, and it stays the default.
`GLEANVOLT_MCP_TRANSPORT=http` builds the other host instead: one long-running process that any number
of clients reach over the network at the same time.

That is what [Home Assistant's `mcp` integration](https://www.home-assistant.io/integrations/mcp/)
needs. It is a client that points at a URL and cannot spawn anything, so something has to be listening
before it can be configured at all.

```bash
docker run -d --name gleanvolt-mcp --restart unless-stopped -p 8091:8091 \
  -e GLEANVOLT_URL=http://<the installation>:8090 \
  -e GLEANVOLT_API_KEY=<the key> \
  ghcr.io/mpospisil/gleanvolt-mcp:latest
```

Nothing is built here. That tag is a multi-platform manifest list, so the same name pulls the right
image on a Pi, an x64 server or a Windows host — see [Container images](#container-images).

The image sets `GLEANVOLT_MCP_TRANSPORT=http` itself — nothing is attached to its stdin, so no other
mode would work — and runs as a non-root user. Confirm it came up on the address you expect, and on
the build you expect:

```
Gleanvolt MCP 1.0.0 (31bf347) serving http://gleanvolt.local:8090/ as 9 tools at http://0.0.0.0:8091/mcp; writes are disabled.
```

A version of `0.0.0-dev` with no commit means a local build rather than anything CI published.

As a service alongside Home Assistant in the same compose stack:

```yaml
  gleanvolt-mcp:
    image: ghcr.io/mpospisil/gleanvolt-mcp:latest
    restart: unless-stopped
    environment:
      GLEANVOLT_URL: http://<the installation>:8090
      GLEANVOLT_API_KEY: ${GLEANVOLT_MCP_API_KEY:?}
      GLEANVOLT_MCP_ALLOW_WRITES: ${GLEANVOLT_MCP_ALLOW_WRITES:-false}
    # No `ports:` when Home Assistant is on this network. It reaches the container by service name,
    # and publishing to the host would put the endpoint on the LAN for nothing.
    expose:
      - 8091
```

Then in Home Assistant, **Settings → Devices & services → Add integration → Model Context Protocol**,
and give it the URL:

```
http://gleanvolt-mcp:8091/mcp
```

`http://<the host>:8091/mcp` if you published the port instead. The path is `/mcp` and is not
configurable. Ignore the field's help text, which still says "the SSE endpoint" — the integration tries
Streamable HTTP first and only falls back to SSE if that is refused, and the label has not caught up.
The integration calls `initialize` when you submit the form, so a wrong address or an unreachable
installation is a failure in the dialog rather than a silent no-op later. The tools then
appear to whichever conversation agent you have given the MCP integration's tools to.

**On authentication.** Home Assistant's config flow asks for a URL and nothing else — a bearer token
has no field to go in, and the only credential it can supply is OAuth, with a client id and secret
this server has no use for. Setting a token alone makes the integration fail at `initialize` with a
401. Two ways around it:

- **Home Assistant only:** leave `GLEANVOLT_MCP_HTTP_TOKEN` unset and keep the endpoint on a network
  you trust: a compose network with no published port, or a LAN behind your router.
- **Home Assistant and other clients, one server:** keep the token and trust this machine, as below.

#### One server for Home Assistant and Claude Code

When Home Assistant runs on the same host with host networking (the Home Assistant container, or Home
Assistant OS's own network), give this server host networking too, keep the token, and trust loopback:

```bash
docker run -d --name gleanvolt-mcp --restart unless-stopped --network host \
  -e GLEANVOLT_URL=http://<the installation>:8090 \
  -e GLEANVOLT_API_KEY=<the key> \
  -e GLEANVOLT_MCP_HTTP_TOKEN=<the token> \
  -e GLEANVOLT_MCP_HTTP_TRUST_LOOPBACK=true \
  ghcr.io/mpospisil/gleanvolt-mcp:latest
```

The second line of its log says so: *"Requests from this machine come in without the token
(GLEANVOLT_MCP_HTTP_TRUST_LOOPBACK); every other address needs it."* Then:

- **Home Assistant** gets `http://127.0.0.1:8091/mcp`. Not `localhost`, which may resolve to `::1`
  while the server listens on IPv4 only. Not the host's LAN address either: a request to it comes from
  that address, not loopback, and needs the token.
- **Claude Code** and anything else on the network keep sending the token, exactly as before.

Host networking is the point, not a detail. Published from a bridge network (`-p 8091:8091`), every
request reaches the container from Docker's gateway (`172.17.0.1`), never loopback, so the trust has
nothing to match and Home Assistant gets a 401: safe, but not working. With host networking the server
sees each connection's real address. It never reads `X-Forwarded-For` or similar headers, so a client
can't claim to be local. The catch is anything else on the host that relays traffic to port 8091: a
reverse proxy there would make every request it forwards look local. Don't put one in front of it.

Everything on the host can use the tools without the token, Home Assistant's add-ons and other
containers with host networking included, with writes if writes are on. Trust that host the way you'd
trust the token.

The token is there for the clients that *can* send one. Claude Code reaches the same running server
with it:

```bash
claude mcp add --transport http gleanvolt http://<the host>:8091/mcp \
  --header "Authorization: Bearer <the token>"
```

`<the token>` is `GLEANVOLT_MCP_HTTP_TOKEN`, not `GLEANVOLT_API_KEY` — see
[Two secrets, not one](#two-secrets-not-one). The API key never leaves the server.

A few consequences of one process serving everybody, worth knowing before you enable writes on it:

- **The write switch is now per-server, not per-client.** Over stdio each client gets its own process
  and its own `GLEANVOLT_MCP_ALLOW_WRITES`. Here one setting decides for every client at once, and a
  Home Assistant voice assistant is not a place where a person is reliably watching the conversation.
  Read-only is the sensible default for a shared instance.
- **Attribution collapses to one name.** This server sends its single `GLEANVOLT_API_KEY` on every
  call, so every action from every client lands in the charging session under that one key's name. If
  you want to tell Home Assistant's writes apart from Claude Code's, run two containers with two keys —
  `Api__Keys__home-assistant` and `Api__Keys__claude-mcp` — on two ports.
- **Home Assistant gives a tool call ten seconds.** `gleanvolt_quote_plan` and a wide
  `gleanvolt_energy_intervals` are the two that can take longer than that on a busy Pi; this server
  allows the installation thirty, so a slow answer reaches Home Assistant as a timeout on its side
  while the call itself completes.

#### Turning writes on

Having read those, the switch is one more variable on the container. It is the same
`GLEANVOLT_MCP_ALLOW_WRITES` as over stdio — what changes is that here it decides for every client at
once, so set it on a server whose endpoint you know who can reach.

```bash
docker run -d --name gleanvolt-mcp --restart unless-stopped -p 8091:8091 \
  -e GLEANVOLT_URL=http://<the installation>:8090 \
  -e GLEANVOLT_API_KEY=<the key> \
  -e GLEANVOLT_MCP_ALLOW_WRITES=true \
  ghcr.io/mpospisil/gleanvolt-mcp:latest
```

Under Compose the variable is already wired to `.env`, so nothing in the service definition changes:

```bash
# .env, alongside the compose file
GLEANVOLT_MCP_ALLOW_WRITES=true
```

**A running container cannot be switched.** The tool list is built once, at launch, so a server that
came up read-only stays read-only however the environment changes underneath it — and an MCP client
caches what it was advertised on top of that. The container has to be replaced, not restarted:

```bash
docker rm -f gleanvolt-mcp     # then the docker run above
docker compose up -d gleanvolt-mcp   # recreates it, because the environment changed
```

`docker restart` is the one that looks like it worked and did not: same container, same process
arguments, same twelve tools.

Confirm it on the first line of the log rather than by trying a control tool — eighteen and `ENABLED`,
where a read-only server says twelve and `disabled`:

```
Gleanvolt MCP 1.0.0 (31bf347) serving http://gleanvolt.local:8090/ as 18 tools at http://0.0.0.0:8091/mcp; writes are ENABLED.
```

```bash
docker logs gleanvolt-mcp | head -2
```

Twelve tools and `disabled` means the variable never reached the process — under Compose that is usually
an `.env` in a different directory from the one `docker compose` was run in. The value is matched
against `true` case-insensitively and nothing else: `1`, `yes` and `on` all leave the server read-only,
deliberately, because a typo should leave the hardware alone.

Two things worth settling before this is a permanent part of the stack. Give the server **its own API
key** on the installation — every write lands in the charging session under that key's name, and
`Api__Keys__claude-mcp` is the difference between *"API (claude-mcp) started Targeted"* and an
anonymous entry. And decide whether Home Assistant should have it: the six control tools become
available to whichever conversation agent holds the MCP integration's tools, which is a voice assistant
acting without a person necessarily reading the reply. Running two containers — one read-only for Home
Assistant, one with writes for Claude Code, two keys, two ports — is the honest way to have both.

The server is stateless: no session is kept between requests, which is what Home Assistant's pattern of
opening a connection per tool call and closing it again actually wants. Only the Streamable HTTP
endpoint is mapped — the legacy `/sse` and `/message` pair is off, and Home Assistant tries Streamable
HTTP first.

## Container images

[`publish-image.yml`](.github/workflows/publish-image.yml) builds this server for three platforms and
pushes them to GHCR on every push to `main` and every `v*` tag. The point is that **you never build on
the target machine**: on a Raspberry Pi a local build means pulling the .NET SDK image and compiling
from source, which is slow enough to be worth avoiding once and for all.

```
ghcr.io/mpospisil/gleanvolt-mcp
```

One name covers every platform. That is a **multi-platform manifest list**, so the same tag resolves to
the correct image on a Raspberry Pi, an x64 Linux server or a Windows host — you name a version, never
an architecture.

| Tag | What it is | Use it for |
|---|---|---|
| `:latest` | Manifest list, built from `main` | Tracking development |
| `:1.0.0` `:1.0` `:1` | Manifest list, from a `v*` release tag | Normal use |
| `:sha-abc1234` | Manifest list, every build | Rollback to a known-good build |
| `:<version>-linux-arm64` | Single platform | Pinning one architecture |
| `:<version>-linux-amd64` | Single platform | Pinning one architecture |
| `:<version>-nanoserver-ltsc2022` | Single platform | Pinning the Windows image |

Prefer a manifest-list tag. Reach for a platform-suffixed one only when you deliberately want to stop a
host resolving its own architecture.

### Running it on a Raspberry Pi

The case these images exist for: the Pi already runs a Gleanvolt installation deployed the way the
[Gleanvolt wiki](https://github.com/mpospisil/gleanvolt/wiki/Deployment) describes — a Compose project
in `/opt/solax`, the controller on `:8090` — and you want this server alongside it, so Home Assistant
or Claude can read the site and, if you let them, move the charger.

**First, give the installation a key of its own.** Nothing below works without it, and the API is off
by default. The shipped `docker-compose.yml` wires exactly one key, named `client`, whose secret comes
from `/opt/solax/.env`:

```bash
# /opt/solax/.env
API_ENABLED=true
API_KEY=<a long random secret>          # openssl rand -hex 32
```

The key's **name** is what lands in the log and in the recorded charging session as the source of an
action, so a key of this server's own is worth the one extra line — *"API (claude-mcp) started
Targeted"* beats an anonymous write. Add it to the `gleanvolt-controller` service and to `.env`:

```yaml
      Api__Keys__claude-mcp: ${MCP_API_KEY:-}
```

`GLEANVOLT_API_KEY` below is the **secret**, never the name.

**Then pull the image.** Not build — the Pi resolves `linux/arm64` from the manifest list itself:

```bash
docker pull ghcr.io/mpospisil/gleanvolt-mcp:latest
```

#### Option A — a service in the existing stack (recommended)

Add it to `/opt/solax/docker-compose.yml`. On that network it reaches the controller by service name,
and Home Assistant reaches it by service name in turn, so nothing has to be published to the LAN:

```yaml
  gleanvolt-mcp:
    image: ghcr.io/mpospisil/gleanvolt-mcp:${MCP_IMAGE_TAG:-latest}
    container_name: gleanvolt-mcp
    restart: unless-stopped
    environment:
      # The controller's service name on this network -- no IP, no mDNS, and it keeps working when
      # the Pi's address changes.
      GLEANVOLT_URL: http://gleanvolt-controller:8090
      GLEANVOLT_API_KEY: ${MCP_API_KEY:?}
      GLEANVOLT_MCP_ALLOW_WRITES: ${MCP_ALLOW_WRITES:-false}
    # No `ports:`. Home Assistant is on this network, and publishing 8091 would put an endpoint that
    # can move a charger on the LAN for nothing.
    expose:
      - 8091
    mem_limit: 128m
    depends_on:
      - gleanvolt-controller
```

```bash
cd /opt/solax
docker compose up -d gleanvolt-mcp
docker compose logs gleanvolt-mcp
```

Then point Home Assistant at `http://gleanvolt-mcp:8091/mcp`, exactly as in
[Serving it over HTTP](#serving-it-over-http) above.

#### Option B — a standalone container on the same Pi

If you would rather not touch the deployment's compose file:

```bash
docker run -d --name gleanvolt-mcp --restart unless-stopped -p 8091:8091 \
  -e GLEANVOLT_URL=http://192.168.2.7:8090 \
  -e GLEANVOLT_API_KEY=<the secret> \
  ghcr.io/mpospisil/gleanvolt-mcp:latest
```

**Not `localhost`.** Inside a container that is the container's own loopback, not the Pi's, and the
connection is refused with nothing in the controller's log to show for it. Use the Pi's LAN address as
above, or `--network container:gleanvolt-controller`, or join the deployment's network with
`--network solax_default` and go back to using the service name.

#### Reaching it from another machine

Both options above leave the endpoint on the Pi. Option A publishes nothing at all — Home Assistant
reaches it over the Compose network — and Option B publishes it on the Pi's own interfaces. To drive it
from a PC on the same network, say Claude Code on a laptop, two things have to change: the port has to
be published, and the endpoint is then on your LAN rather than inside a container network, which is the
point at which the token stops being optional.

**Publish the port.** If you took Option A, that is a `ports:` entry — `expose:` alone does not make it
reachable from off the host:

```yaml
    ports:
      - "8091:8091"
```

Nothing changes inside the container. The server already binds every interface it has —
`http://0.0.0.0:8091`, which the startup line says out loud — so `-p` is the only switch involved and
`GLEANVOLT_MCP_HTTP_URL` can stay unset.

**Then put a token on it.** On a Compose network the absence of one was defensible; on a LAN it means
anyone who can reach the Pi gets the tools, and if writes are on, the charger. The variable is fixed at
container creation, like the write switch, so this is a recreate rather than a restart:

```yaml
    environment:
      GLEANVOLT_MCP_HTTP_TOKEN: ${MCP_HTTP_TOKEN:?}     # openssl rand -hex 32
```

```bash
cd /opt/solax
docker compose up -d gleanvolt-mcp     # recreates it, because the environment changed
```

**Check it from the PC before registering anything.** Two probes, in order — the first says whether the
port is reachable at all, the second whether the server behind it is the one you think:

```bash
nc -vz raspberrypi.local 8091

curl -s -o /dev/null -w '%{http_code}\n' -X POST http://raspberrypi.local:8091/mcp \
  -H 'Content-Type: application/json' \
  -H 'Accept: application/json, text/event-stream' \
  -H 'Authorization: Bearer <the token>' \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"probe","version":"1"}}}'
```

`200` is the answer you want. `401` means the token is wrong or missing — the body says which variable
it wanted. A hang or a refused connection is the Pi's firewall or a `ports:` entry that never took;
`docker ps` on the Pi shows `0.0.0.0:8091->8091/tcp` when it did.

**Then register it.** The URL and the header are stored with the registration, so this is typed once:

```bash
claude mcp add --transport http gleanvolt http://raspberrypi.local:8091/mcp \
  --header "Authorization: Bearer <the token>"
```

Again, that is `GLEANVOLT_MCP_HTTP_TOKEN` and not the installation's API key — two different secrets,
guarding two different hops ([Two secrets, not one](#two-secrets-not-one)).

`/mcp` in Claude Code then lists what it was actually given — twelve tools, or eighteen if you enabled
writes on the container.

**On the address.** `raspberrypi.local` is mDNS and resolves from most desktops but not from every
network; use the Pi's IP if it does not. Either way the address is baked into the registration, so give
the Pi a DHCP reservation on your router — a Pi that moves to a new lease leaves every client pointing
at nothing, and the failure arrives as a tool that has quietly stopped existing.

**If Home Assistant is also using it, run two containers.** Home Assistant's config flow cannot send a
bearer token, so a single container cannot be both token-protected for your PC and reachable by Home
Assistant: setting the token makes Home Assistant fail at `initialize` with a 401. Two services solve
it honestly, and separate the write switch and the attribution at the same time:

```yaml
  # Home Assistant's, on the Compose network only. No token, because it cannot send one; read-only,
  # because a voice assistant is not a place where a person is reliably watching.
  gleanvolt-mcp:
    image: ghcr.io/mpospisil/gleanvolt-mcp:latest
    environment:
      GLEANVOLT_URL: http://gleanvolt-controller:8090
      GLEANVOLT_API_KEY: ${HA_API_KEY:?}
    expose:
      - 8091

  # Yours, published and token-protected. Writes here if you want them anywhere.
  gleanvolt-mcp-lan:
    image: ghcr.io/mpospisil/gleanvolt-mcp:latest
    environment:
      GLEANVOLT_URL: http://gleanvolt-controller:8090
      GLEANVOLT_API_KEY: ${MCP_API_KEY:?}
      GLEANVOLT_MCP_HTTP_TOKEN: ${MCP_HTTP_TOKEN:?}
      GLEANVOLT_MCP_ALLOW_WRITES: ${MCP_ALLOW_WRITES:-false}
    ports:
      - "8091:8091"
```

Only the host side of the published port has to be unique — both containers listen on 8091 inside
their own network namespace, and only the second one has a host port at all. Give them two keys on the
installation, `Api__Keys__home-assistant` and `Api__Keys__claude-mcp`, and the charging session records
which of the two started a charge.

#### Four things that actually bite on a Pi

- **`mem_limit` is silently ignored** until cgroup memory accounting is enabled — Raspberry Pi OS ships
  with it off, `docker stats` shows `0B / 0B`, and nothing warns you. The fix is one line in
  `cmdline.txt` and a reboot: see
  [Platforms](https://github.com/mpospisil/gleanvolt/wiki/Platforms) in the Gleanvolt wiki.
- **Leave writes off unless you mean it.** In HTTP mode `GLEANVOLT_MCP_ALLOW_WRITES` is one switch for
  every client at once, and a voice assistant is not a place where a person is reliably watching the
  conversation. See [Writes are opt-in](#writes-are-opt-in).
- **Leave `GLEANVOLT_MCP_HTTP_TOKEN` unset for Home Assistant.** Its config flow has no field for a
  bearer token, so setting one makes the integration fail at `initialize` with a 401. The token is for
  clients that can send one, such as `claude mcp add --transport http … --header "Authorization: Bearer …"`.
  If you need both, that is two containers — see
  [Reaching it from another machine](#reaching-it-from-another-machine).
- **Read the first log line before trusting anything.** It names the build, the installation, the tool
  count and the write state in one place:

  ```
  Gleanvolt MCP 1.0.0 (31bf347) serving http://gleanvolt-controller:8090/ as 9 tools at http://0.0.0.0:8091/mcp; writes are disabled.
  ```

  `0.0.0-dev` with no commit means a local build, not a published image. A missing or malformed
  variable exits at launch with the reason on stderr instead of starting a server whose every tool
  would answer with the same connection error.

#### Upgrading, and going back

```bash
cd /opt/solax
docker compose pull gleanvolt-mcp && docker compose up -d gleanvolt-mcp
```

Nothing is lost by restarting this container — it holds no state, keeps no session and stores nothing
on disk. To go back to a build that worked, pin the tag rather than hunting for the old image:
`MCP_IMAGE_TAG=sha-abc1234` in `.env`, then the same two commands.

### Windows

The Windows image is Nano Server `ltsc2022`, which runs on both Windows Server 2022 and 2025 hosts; the
daemon must be in **Windows containers** mode. It is amd64 only — there is no arm64 Windows image, and
the manifest list simply has nothing to offer an arm64 Windows host.

```bat
docker run -d --name gleanvolt-mcp --restart unless-stopped -p 8091:8091 ^
  -e GLEANVOLT_URL=http://192.168.2.7:8090 ^
  -e GLEANVOLT_API_KEY=<the secret> ^
  ghcr.io/mpospisil/gleanvolt-mcp:latest
```

Unlike the controller, this server needs no timezone configuration on Windows: it records nothing and
stamps nothing with a local date, and the build already sets `InvariantGlobalization`.

### Building one yourself

Only needed to test an unreleased change — the published images are cross-compiled rather than
emulated, so no QEMU is involved and an amd64 machine produces an arm64 image at full speed.

```bash
docker build --platform linux/arm64 -t gleanvolt-mcp .
docker build --platform linux/amd64 -t gleanvolt-mcp .

# Windows needs its own Dockerfile -- a Dockerfile targets one OS, and a Windows
# runtime stage only assembles on a Windows daemon.
docker build -f Dockerfile.windows -t gleanvolt-mcp:nanoserver .
```

A build with no `--build-arg VERSION=` is stamped `0.0.0-dev`, which is the point: it says at startup
that it is a local build rather than claiming a version it does not have.

## The contract

`contract/openapi.json` is a checked-in copy of the document the installation serves at
`/api/v1/openapi.json`. Every route this server calls and every field it sends is held against it by
the test suite:

```bash
dotnet test
```

That file is the seam between the two repositories. Refresh it when the API changes, and read the
diff — a failing test here means a tool would have gone on calling something that moved.

```bash
curl -s http://gleanvolt.local:8090/api/v1/openapi.json > contract/openapi.json
dotnet test
```

## Deliberate omissions

- **Tools are curated, not generated one-per-endpoint.** A generated surface gives a model a dozen
  near-identical names and it picks wrong. `gleanvolt_overview` folds two calls together because a
  state of charge means little without the pack size.
- **Parameters are flat, not nested.** The API's targeted request has a nested `editable` object; the
  tools take `notBefore`, `notAfter`, `maxGridEnergyWh`, `lowTariffOnly` and `maxPricePerKwh` directly, because a model
  fills flat arguments in correctly far more often than nested ones. `forbiddenWindows` is not exposed for the
  same reason — a list of objects is where flat stops working, and it can be added when something
  actually needs it.
- **Responses are passed through as the API's own JSON.** The model reads JSON; a local DTO for every
  response would only be a second place for the contract to be wrong.

## Licence

MIT — see [LICENSE](LICENSE). The controller it talks to is licensed separately.
