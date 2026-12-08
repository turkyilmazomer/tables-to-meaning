# Operations

How to run, configure, host and check Tables to Meaning. For the code structure see
[architecture.md](architecture.md); for model providers see [llm-providers.md](llm-providers.md).

## Running it

| Way | Command | Address |
|---|---|---|
| Docker (closest to production) | `docker compose up --build` | http://localhost:8080 |
| Development (API + Vite dev server) | `dotnet run --project src/TablesToMeaning.AppHost` | the Aspire dashboard lists both |
| API only | `dotnet run --project src/TablesToMeaning.Api` | http://localhost:5080 |

Health: `GET /health` (ready) and `GET /alive` (process up).

The app is a single process with no database server. Each session is a folder: a private copy of the SQLite file and
the artifacts the pipeline writes. Sessions are deleted 24 hours after they were created; nothing is shared between
them except the knowledge graph cache of the bundled samples (below).

## Configuration

Every setting is in [appsettings.json](../src/TablesToMeaning.Api/appsettings.json) and can be overridden with an
environment variable: replace `:` with `__` (`Ingest:MaxFileBytes` → `Ingest__MaxFileBytes`).

| Setting | Default | What it does |
|---|---|---|
| `Ontology:BaseIri` | `https://ontology.omerturkyilmaz.com/` | Namespace of every ontology: `{BaseIri}{sample}/` (see below) |
| `Sessions:Root` | system temp folder; `/tmp/sessions` in the image | Where session folders and the cache live |
| `Sessions:TimeToLive` | `1.00:00:00` | Age at which a session is deleted |
| `Ingest:MaxFileBytes` / `MaxTables` / `MaxTotalRows` | 20 MB / 100 / 2,000,000 | Upload limits; a larger upload is refused |
| `KnowledgeGraph:MaxTriples` | 200,000 | Triple limit (ontology, data and inferences together). An upload whose estimate is above it is accepted with a warning that the knowledge graph will be truncated |
| `KnowledgeGraph:WarmCache` | `true` | Builds the bundled samples' knowledge graphs at startup |
| `RateLimits:SessionsPerMinute` | 5 | New sessions (sample or upload) per client address per minute |
| `RateLimits:QueriesPerMinute` | 20 | Questions and Break it runs per client address per minute |
| `SqlGuard:TimeoutSeconds` / `MaxRows` | 2 / 500 | Limits of every generated query |
| `QueryQuota:*` | off | Free-text questions with the server's model ([querying.md](querying.md#free-text-questions)) |
| `Llm:*` | `Provider=None` | Model provider ([llm-providers.md](llm-providers.md)) |
| `ForwardedHeaders:*` | trust loopback only | Which proxy may tell the client address (see Hosting) |
| `HostRedirect:TargetUrl` / `FromHosts` | empty (off) | Page visits (GET, HEAD) to a listed host name get a permanent redirect (301) to the main address, path and query kept; `/mcp`, `/health` and `/alive` are never redirected (see Hosting) |

Over the limits a client gets `429` with `Retry-After: 60`. The limits use the client address, so they are only as
good as the forwarded-headers setting behind a proxy.

## Ontology IRIs

The ontologies use `https://ontology.omerturkyilmaz.com/` as their base IRI (vocabulary:
`https://ontology.omerturkyilmaz.com/vocab#`), the project's own domain, so exported files do not depend on the
hosting. The IRIs name things; they do not have to resolve. Railway's generated address (`*.up.railway.app`, below) is
deliberately not used: it belongs to the hosting and may change with it.

To use a domain of your own, one environment variable is enough:

```bash
Ontology__BaseIri=https://ontology.your-domain.dev/
```

The value must be an absolute `http` or `https` IRI ending with `/` (or `#`). After a restart, new sessions get
`https://ontology.your-domain.dev/chinook/`, `…/aero/` and so on, in the graph, the Turtle views and every export.
Nothing else needs to change:

- the precomputed sample files hold no IRIs, so ready-made questions and walkthrough checks are not affected;
- the knowledge graph cache key includes the namespace, so a cache on a persistent volume never hands out graphs with
  the old IRIs (a test covers this);
- sessions started before the change keep their old namespace until they expire.

Independently, the Export panel lets a user write any base IRI into one download without changing the server.

The app's own annotation vocabulary (provenance, source table and column, metric properties) has the prefix `ttm:`
and the fixed namespace `https://ontology.omerturkyilmaz.com/vocab#` (`TablesToMeaningVocabulary`). It does not
follow `Ontology__BaseIri` on purpose: a vocabulary's IRIs should be the same in every installation. Moving it to a
domain of your own is a one-line change in that class (and its snapshot tests).

The IRIs do not have to resolve. If you later want them to (Linked Data style), serve the Turtle export at that address;
the app does not do it.

## MCP endpoint

`/mcp` serves the tools for the user's own agent. Its settings (section `Mcp`: on/off, allowed origins, limits per MCP
session, per context and server-wide, the per-address safety net, context lifetime, public base URL for watch links) and
why the limits are not per address are in [mcp.md](mcp.md#limits). On Railway nothing needs to be set: the defaults
apply, and watch links use the address the request came to.

## Usage counts

The server keeps anonymous daily counts, nothing else about its users: app sessions per sample and uploads, agent
conversations (MCP contexts) per sample or own session, agent queries that ran or failed, and the kind of agent client
(`claude-ai`, `claude-code`, `vscode`, `cursor`, `other`, from the name the client gives or its User-Agent; the raw
value is not kept). Keys come from a fixed set; no address, id, question or value is counted. The server's own hidden
sample sessions are not counted. 90 days are kept.

- **Where:** in memory, written every 5 minutes and at shutdown to `usage/usage.json` next to the sessions
  (`Usage:Path` to change). Without a volume (Railway's default here) the counts start again at every deploy or restart.
- **Logs:** every hour one line, `Usage 2026-12-07: app.sessions.sample.chinook=12, mcp.clients.claude-ai=3, …`.
- **API:** `GET /api/usage` with the header `X-Usage-Token: <Usage:Token>` returns the days. Without `Usage:Token`
  the endpoint does not exist (404); a wrong token gets 401.

## Releases

A version tag publishes the Docker image to GitHub Container Registry and creates a GitHub release
(`.github/workflows/release.yml`):

```bash
git tag -a v1.0.0 -m "Tables to Meaning 1.0.0"
git push origin v1.0.0
```

- The image is built for `linux/amd64` and `linux/arm64`. The web and .NET build stages run on the runner's platform
  (`FROM --platform=$BUILDPLATFORM`); their output is portable, so only the small runtime stage runs under emulation.
- Tags: `1.0.0`, `1.0`, `1` and `latest`, at `ghcr.io/turkyilmazomer/tables-to-meaning`.
- The release gets generated notes and the `docker run` line.
- Keep `<Version>` in `Directory.Build.props` and `version` in `web/package.json` equal to the tag.
- **Once, after the first release:** a new GHCR package is private. Open the package on GitHub (profile → Packages →
  tables-to-meaning → Package settings) and set its visibility to public, or `docker pull` asks for a login.

## Hosting on Railway

Railway builds the [Dockerfile](../Dockerfile) as it is. Service settings:

| Variable | Value | Why |
|---|---|---|
| `ForwardedHeaders__TrustAllProxies` | `true` | The service is reachable only through Railway's edge, whose addresses are not fixed |
| `ForwardedHeaders__ForHeaderName` | `X-Real-IP` | Railway documents `X-Real-IP` as the client address it sets; checked after deploy (below) |
| `HostRedirect__TargetUrl` | `https://ontology.omerturkyilmaz.com` | The main address |
| `HostRedirect__FromHosts__0` | `tables-to-meaning-production.up.railway.app` | The address Railway generated: page visits there move to the main address |
`Ontology__BaseIri` is not set: the default `https://ontology.omerturkyilmaz.com/` applies (see Ontology IRIs).

The demo is served at https://ontology.omerturkyilmaz.com (a Railway custom domain: a CNAME to the service's Railway
target and a TXT verification record, DNS only, certificate by Railway). The address Railway generates
(`https://<service>.up.railway.app`) stays on, because Railway has no redirect rules of its own: the app redirects page
visits there to the main address (`HostRedirect`). `/mcp` is left alone there, so an assistant set up with the old
address keeps working, and so are the health checks.
Generate it with target port **8080** (`ASPNETCORE_HTTP_PORTS` in the image). Railway terminates HTTPS at its edge.

**Storage.** Without a volume, sessions live in the container's ephemeral disk (`/tmp/sessions`) and are lost on every
redeploy; for a demo whose sessions last at most a day that is acceptable, and the cache is rebuilt at startup. A
session takes about 1 MB before step 3 and 10–12 MB once its knowledge graph is built; the cache about 20 MB for all
three entries (measured on 7 December 2026). Railway's ephemeral limit is 1 GB on the free plan (about 80 sessions
with a knowledge graph) and 100 GB on paid plans. A volume
is not needed; if you add one, Railway mounts it as root, which the image's non-root user cannot write to without
running as root (`RAILWAY_RUN_UID=0`), so it is not recommended.

**Hardening on Railway.** The image runs as the non-root user of the .NET image. The read-only root filesystem, the
dropped Linux capabilities and `no-new-privileges` in [docker-compose.yml](../docker-compose.yml) are `docker run`
options; Railway has no setting for them, so they apply to self-hosting with Compose only.

**Model.** Without `Llm__Provider`, the demo answers ready-made questions from precomputed traces (no model) and
free text only with a key the user brings in the browser (sent per request, never stored or logged). To let everyone
ask a few free-text questions with the server's key, follow [querying.md](querying.md#free-text-questions): set the
key as a Railway variable, give it a spend limit in the Anthropic Console, then turn the quota on.

**After deploying, check the client address cannot be spoofed.** Create six sessions within a minute, each claiming a
different address; the sixth must be refused:

```bash
for i in 1 2 3 4 5 6; do
  curl -s -o /dev/null -w '%{http_code}\n' -X POST https://<your-app>.up.railway.app/api/sessions \
    -H 'Content-Type: application/json' -H "X-Real-IP: 203.0.113.$i" -H "X-Forwarded-For: 198.51.100.$i" \
    -d '{"sampleId":"aero"}'
done   # expected: 202 five times, then 429
```

If all six succeed, Railway passes the client's header through: switch `ForwardedHeaders__ForHeaderName` to the
other header and repeat.

## Knowledge graph cache

The knowledge graph (mapping, shapes, materialized data, inferences, quality report) is the expensive part: about
10 seconds of CPU per build for a sample. For the bundled samples it is cached on disk next to the sessions
(`{Sessions:Root}/.kg-cache/`), keyed by the sample, the ontology namespace, the schema, every decision and the triple
limit. A session whose decisions match an entry gets a file copy of it instead of a build. At startup the app builds
the most common entry per sample in a hidden session it then deletes: Auto mode, which in Explore applies the
walkthrough's answers, so it also serves users who follow the walkthrough themselves.
At most 12 entries are kept; the oldest goes first. Uploaded databases are never cached.

## Load measurements

`scripts/loadtest.py` runs simulated Explore users against an instance: create a session, wait for the pipeline, run
Auto mode, wait for the knowledge graph, ask a ready-made question (no model). It needs only Python 3:

```bash
python3 scripts/loadtest.py --base http://localhost:8080 --users 30 --sample chinook
```

Raise `RateLimits__SessionsPerMinute` on the instance under test for the run (all simulated users share one address),
and watch CPU and memory next to it (`docker stats`, or the Railway metrics page).

Measured locally on 7 December 2026 with `docker compose` (8 CPUs, 7.65 GiB, arm64); median and maximum seconds per
user; CPU 100% = one core:

| Run | Wall | Pipeline | Knowledge graph | CPU peak / mean | Memory peak |
|---|---|---|---|---|---|
| Idle, after the warm-up | | | | 0.6% | 277 MiB |
| Warm cache, 30 users, Chinook | 4.4 s | 1.75 / 3.66 | 0.53 / 0.61 | 248% / 185% | 331 MiB |
| Warm cache, 30 users, aero | 2.9 s | 1.10 / 2.22 | 0.16 / 0.65 | 231% / 140% | 362 MiB |
| Cold (no warm-up, empty cache), 5 users, aero | 11.7 s | 0.58 / 0.58 | 10.93 / 10.94 | 211% / 147% | 302 MiB |
| Cold, 30 users, Chinook | 12.0 s | 2.23 / 3.95 | 8.51 / 10.13 | 354% / 187% | 620 MiB |
| The same 30 Chinook users again (cache filled) | 4.6 s | 2.24 / 3.81 | 0.54 / 0.66 | 187% / 128% | 678 MiB |

In a cold run the first session of a set of decisions builds the graph and the others restore it once it is stored,
so 30 users cost about one build. Ready-made questions take 20–30 ms. The first version of the cache restored by
reading and writing the artifacts as text: 30 warm Chinook users then waited 17 s for the knowledge graph and memory
reached 1.36 GiB; restoring by file copy brought that to 0.5 s and 331 MiB. The load test also found a race (a status
request reading the file a restore was replacing failed with HTTP 500); restores now copy beside the file and move it
into place, and a test reproduces the race.

### On Railway

Measured on 7 December 2026 against the public deployment (Hobby plan, region
`asia-southeast1`, client in Turkey, so every request includes about 0.45 s of network round trip), with the rate
limits raised to 1000 for the run and removed afterwards; median and maximum seconds per user, no failures:

| Run | Wall | Pipeline | Knowledge graph | Question |
|---|---|---|---|---|
| 30 users, Chinook | 24.0 s | 5.47 / 8.89 | 15.45 / 19.77 | 0.60 / 0.66 |
| 30 users, aero | 3.9 s | 1.18 / 2.13 | 0.34 / 0.36 | 0.35 / 0.44 |
| 5 users, Northwind | 2.5 s | 0.34 / 1.17 | 0.34 / 0.36 | 0.35 / 0.35 |

CPU peaked at 2.63 vCPU and memory at 1.32 GB. Every knowledge graph came from the cache (warmed about 40 s after
start). The 30 Chinook restores still took about 15 s: they copy some 300 MB to the ephemeral disk at once, and the
disk is the bottleneck; aero's and Northwind's entries are small. Memory stayed at 1.32 GB after the run because the
server garbage collector keeps what it took; `DOTNET_gcServer=0` (workstation GC) makes it return memory when idle.

The spoofing check above passed: with forged `X-Real-IP` and `X-Forwarded-For` headers, the sixth session request in
a minute got 429 and the twenty-first query 429.

**Monthly cost.** Railway bills $20 per vCPU-month and $10 per GB-month of memory, per second of use; the Hobby plan
costs $5 and includes $5 of usage. Idle CPU is negligible, so memory decides: about $3–4 a month at 300–400 MB, about
$13 at 1.3 GB.

## Export check

`scripts/check-exports.sh` checks the OWL exports with [ROBOT](https://robot.obolibrary.org/) (the OWL API, which
Protégé also uses). It is optional and not part of CI; it needs Docker and a running instance:

```bash
docker compose up -d --build
scripts/check-exports.sh                 # or: scripts/check-exports.sh https://<your-app>.up.railway.app
```

For each sample it exports the ontology Auto mode builds as RDF/XML, with and without provenance annotations, and runs
`robot validate-profile --profile DL` (is it OWL 2 DL), `robot reason --reasoner HermiT` (is it consistent, with no
unsatisfiable classes) and `robot convert --format ofn` (does the OWL API read every axiom). The ROBOT image is pinned
by digest (`obolibrary/robot:v1.9.10`).

Results on 7 December 2026: **all 18 checks pass** (3 samples × 2 provenance settings × 3 checks); HermiT reported no
warnings.

| Sample | Classes | Object properties | Data properties |
|---|---|---|---|
| aero | 10 | 27 | 44 |
| Chinook | 11 | 20 | 62 |
| Northwind | 13 | 23 | 84 |

(Counts include `skos:Concept`, `skos:ConceptScheme` and `ttm:Metric`.)

The first run failed the DL profile in all six exports, and the fixes are in the ontology writer: `skos:Concept` and
`skos:ConceptScheme` were used without being declared as classes (so the OWL API read `rdfs:range skos:Concept` as a
datatype range), `skos:altLabel` was not declared as an annotation property, and `xsd:date` (not in the OWL 2
datatype map) was not declared as a datatype. Each declaration is now written when the ontology uses the term.

Opening the same files in Protégé: File → Open → the `.rdf` (or `.ttl`) export; Reasoner → HermiT → Start reasoner.

## Logs

Logs go to standard output. The app's own messages name sessions, samples, pipeline stages and errors; they never
contain a key the user brings (a test checks this), database values or the text of questions. The client address is
used for the rate limits only, and the quota counters keep an HMAC of it with a daily random key.
