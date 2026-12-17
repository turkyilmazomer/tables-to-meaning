# Architecture

Tables to Meaning is one ASP.NET Core process that serves a React app and a JSON API. There is no database server:
each session is a folder on disk. This page explains how the code is split and how a session flows through it. For
running and hosting see [operations.md](operations.md).

## Projects and dependency direction

```text
web (React, Vite, TypeScript, Cytoscape.js)
        │  HTTP + Server-Sent Events
        ▼
Api ──────────────► Application ──────────► Domain
                        ▲                     ▲
Infrastructure ─────────┤─────────────────────┤
Infrastructure.Semantics┘─────────────────────┘
```

| Project | Holds | Depends on |
|---|---|---|
| `Domain` | The model and the rules, as plain C#: schema, ontology, guided-flow decisions and rules, metrics, mapping and shape models, provenance, reason codes | nothing (no project, no package) |
| `Application` | Use cases, the pipeline, the guided flow, the knowledge graph and query services, and the **ports** (interfaces) the infrastructure implements | Domain |
| `Infrastructure` | SQLite (ingest, schema reader, profiler, foreign key inference, SQL guard, materializer), model clients, the file session store, queues and hosted services | Application, Domain |
| `Infrastructure.Semantics` | dotNetRdf: Turtle projection, R2RML and SHACL writers, the rule reasoner, SHACL validation, RDF export | Application, Domain |
| `Api` | Minimal API endpoints and contracts, security (rate limits, forwarded headers, headers), static files | Application, both infrastructures (composition root) |
| `AppHost`, `ServiceDefaults` | Aspire orchestration for development, health checks and telemetry | — |
| `tools/SampleBuilder` | CLI: seeds the aero sample, checks sample checksums, precomputes model output, writes the evaluation tables | Application, Infrastructure |

The direction is enforced by project references: Domain cannot see dotNetRdf, SQLite or a model client. Whatever the
use cases need from the outside world is a port in `Application/Ports` (`ISchemaReader`, `IProfiler`,
`IForeignKeyInferrer`, `ISuggestionEngine`, `ILlmClient`, `IOntologyProjector`, `ISqlGuardedExecutor`,
`ISessionStore`, `IKnowledgeGraphCache`, `IRdfExporter`, …).

## A session, end to end

1. **Create.** `POST /api/sessions` with a sample, or `POST /api/sessions/upload` with a SQLite file. The store copies
   the database into a new folder named by a 128-bit random id. Uploads are checked before anything else: SQLite
   header, read-only and immutable open, `PRAGMA integrity_check`, no virtual tables, size, table and row limits, and
   an estimate of the triples (rows + cells) so the user hears at once if the knowledge graph will be truncated.
2. **Pipeline** (background queue, progress over SSE): schema → profiles → foreign key inference (names and value
   coverage; AI-proposed references only when a model is configured) → direct mapping to an `OntologyModel` → Turtle.
3. **Guided steps 1–4.** Each item of a step gets a suggestion from deterministic rules (`Domain/Guided/Rules`) and,
   where configured, a model; the user decides first, then sees the suggestion with its evidence. Every decision is
   stored; `OntologyBuilder` rebuilds the ontology from the schema and the decisions, so changing an earlier decision
   recomputes everything after it. Auto mode answers every open item: with the walkthrough's answer in Explore
   (the ontology the ready-made answers were prepared with), with the suggestion in Build.
4. **Knowledge graph** (background, after step 3): R2RML mapping → SHACL shapes → materialization from SQLite → rule
   reasoning (an OWL 2 RL subset in C#; each rule also has a readable SPARQL definition in
   `Infrastructure.Semantics/Rules/*.rq`, checked equivalent by tests) → SHACL validation → quality report. One triple
   limit covers it all. For bundled samples the result is cached by sample, namespace, schema and decisions.
5. **Questions (step 5).** Concept linking → deterministic shortest paths in the ontology graph → SQL from a model,
   with only the relevant concepts, mappings, metrics and paths in the prompt. The model writes metrics as
   `{{metric:id}}` and the server expands the certified expression. Every query runs through the SQL guard. The same
   question is also answered with the schema only (ablation). Ready-made questions replay precomputed traces, so the
   samples need no model.
5b. **Ask your AI assistant (MCP).** `/mcp` serves tools (`Application/Agent`, transport in `Api/Mcp`): the agent opens
   a sample (its walkthrough ontology, built once and shared) or a session (with a connection code, once step 3 is done),
   reads the ontology, plans paths and runs one SELECT through the same guard. Each query is recorded as an answer the
   app shows live. With a code that allows building, it can also make the decisions of steps 1 to 4 itself
   (`AgentBuildService`), recorded as `ttm:AgentDecided` and not scored. No model is called on the server. See
   [mcp.md](mcp.md).
6. **Break it (step 6).** A change is applied to a copy of the decisions; the same question runs before and after,
   and the affected decisions are marked.
7. **Export.** Turtle, RDF/XML (OWL) or JSON-LD of the ontology, the R2RML mapping or the SHACL shapes, with any base
   IRI and with or without provenance annotations; or the model other tools read (Apache Ossie, Wren AI), built by
   `Domain/Interchange`. `/api/layers/{sampleId}` serves a sample in every layer without a session
   ([layers.md](layers.md)).

Sessions are deleted after 24 hours by a hosted service.

## Boundaries worth knowing

- **The model never writes RDF, DDL or code.** It returns JSON that a schema validates; the server applies it to the
  model and checks it structurally (up to two repair rounds). Data values in prompts are marked as data.
- **The SQL guard is not a parser.** A separate read-only connection with a SQLite authorizer (reads of allowed tables,
  `WITH RECURSIVE`), a progress handler for the 2-second timeout, a row limit, one statement only, and a small page
  cache with temporary data on disk so a runaway recursion cannot grow memory.
- **Provenance everywhere.** Every class, property and metric carries how it came to be (direct mapping, inferred,
  AI-suggested, accepted, edited) with evidence. Evidence is a reason code plus parameters; the UI words it from
  `web/src/i18n/en.json` (`reason.*`) and the server's English templates (`Domain/ReasonTexts.cs`) are used for RDF.
  A test keeps the two in step.
- **Codes, not sentences.** A rule's reason and a user-facing error travel as a code with parameters
  (`Domain/ReasonTexts.cs`, `Application/Errors/UserErrors.cs`); the English text goes along as a fallback and for the
  model, and the UI words the code in the chosen language (`web/src/i18n/en.json`, `tr.json`). Errors the guard returns
  keep their English message for the model's repair rounds and carry the code for the UI next to it.
- **Deterministic output.** The same model always serializes to the same Turtle (sorted writer), so RDF, R2RML and
  SHACL outputs are pinned with Verify snapshot tests (`tests/TablesToMeaning.Infrastructure.Tests/Snapshots`).

## Web app

`web/src` is organised by concern: `api/` (typed client, SSE), `state/` (the session hook and its reducer), `guided/`
(step logic and formatting), `graph/` (Cytoscape + ELK), `components/` (panels and cards), `i18n/` (every UI string).
Vitest and Testing Library cover components and state.

## Tests

| Project | What it covers |
|---|---|
| `Domain.Tests` | Rules, builders, reason texts |
| `Application.Tests` | Use cases and services with in-memory fakes of the ports |
| `Infrastructure.Tests` | SQLite adapters on the real sample databases, snapshot tests of every RDF output, reasoner equivalence with SPARQL, the SQL guard, the file store and cache |
| `Api.IntegrationTests` | The HTTP API in-process: guided flows, uploads, export, security headers, rate limits, forwarded headers, logs |

No test calls a model; model behaviour is scripted with fakes.
