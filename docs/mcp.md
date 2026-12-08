# Ask your AI assistant (MCP)

[Türkçe](mcp.tr.md) · English

The app is also an MCP server at `/mcp` (Streamable HTTP). A user connects their own AI assistant (Claude, ChatGPT,
Gemini, Mistral Le Chat, Copilot Studio, VS Code, Cursor, Claude Code or any MCP client) and asks there. The agent reads the ontology through the tools, writes
one SELECT, and the server runs it through the same SQL guard as everything else. The server never calls a model on this
path and holds no key. Address: `https://ontology.omerturkyilmaz.com/mcp`.

With a code that allows building, the assistant can also build the ontology itself, step by step
([Building the ontology through MCP](#building-the-ontology-through-mcp)).

## Assistants and setup

Setup per assistant, with the plans each one supports and the official sources:
[README](../README.md#ask-your-ai-assistant). In short (official docs, checked 7 December 2026):

| Assistant | Remote MCP by URL | Plans |
|---|---|---|
| Claude | Custom connector | Every plan (Free: one); Team/Enterprise: an Owner adds it |
| ChatGPT | Developer mode | Business, Enterprise, Edu; Pro with read and fetch only |
| Gemini app | Connected apps, custom app by MCP URL | Personal account, 18+, US; no-auth support not stated |
| Mistral Le Chat | Custom MCP connector, auth *None* allowed | Every plan, added by an admin |
| Microsoft Copilot Studio | MCP tool in an agent, auth *None* allowed | Business licence |
| VS Code, Cursor, Claude Code | Local configuration | Any |

An **Ask your AI assistant** line at the top of the steps panel (from step 1) opens the panel on the right, in three
steps: add the app to the assistant (the address, with a tab per assistant: Claude, ChatGPT, code editors and others,
each with its own steps and official guide), create a connection code with one click, and copy a ready message, in the
UI language and naming no assistant: *"Connect to Tables to Meaning with this connection code: {code}. Then answer this
question about the database: "*. The code editors tab has one-click install links for VS Code
(`vscode:mcp/install?…`, the JSON of the server) and Cursor (`cursor://anysphere.cursor-deeplink/mcp/install?…`, its
base64 configuration). The start page explains the flow and has the same tabs.

## The tools

The tools in this table are read-only (`readOnlyHint: true`, `destructiveHint: false`, `openWorldHint: false`); the build
tools [below](#building-the-ontology-through-mcp) are the only ones that write. The descriptions tell
the agent when to call each tool and in which order; the server's instructions repeat the order, and every result ends
with a `next` hint.

| Order | Tool | Input | Output |
|---|---|---|---|
| 1 | `open_sample` | `sample`: `chinook` \| `northwind` \| `aero` | `context`, `title`, `description`, counts of concepts, relationships and metrics, `watchUrl`, `next` |
| 1 (instead) | `open_session` | `connectionCode` | the same, with `appNote` instead of `watchUrl` |
| 2 | `get_ontology` | `context` | `concepts` (id, label, other names, description, table, `valueList`, attributes with `Table.Column` and type), `relationships` (from, to, the SQL join, at most one, transitive, reverse name), `metrics` (grain, format, the placeholder `{{metric:id}}`, the certified expression), `notes` |
| 3 | `find_paths` | `context`, `from`, `to` (at most 5) | per target: connected, number of equally short paths, `ambiguous`, up to 4 paths with the join of every step |
| optional | `get_values` | `context`, `element` | up to 20 values of a list of values, or the most frequent values of an attribute (from the profile) |
| 4 | `run_query` | `context`, `question` (≤300), `sql` (one SELECT, ≤4000), `concepts` (ids, ≤20) | `ran`, `columns`, up to 50 `rows` (values ≤200 characters), `rowCount`, `truncated`, `expandedSql`, or `error {code, message}`; `unknownConcepts` |

`open_sample` needs no code: the samples are opened with their walkthrough ontology, built once from a hidden session
(the knowledge graph warm-up hands it over at start-up) and shared read-only; queries read the sample's own database.
`open_session` is only for the user's own ontology or upload. Reading and querying need steps 1 to 3 finished (an ontology
with relationships; metrics are optional); a code that allows building opens the session from step 1.

A metric placeholder is expanded by the server with the certified expression, exactly as for the app's own questions
([querying.md](querying.md#metric-macros)). A failed query comes back as `error` with the guard's code
(`guard.action`, `guard.invalid`, `guard.timeout`, …) so the agent can fix it and call `run_query` again with the same
question; the app shows the attempts under one question.

## Building the ontology through MCP

With a code that allows building, the assistant goes through steps 1 to 4 itself, as the user would in the app.

1. In the app (a sample, or an uploaded database), open **Ask your AI assistant** at the top of the steps panel. It is
   there from step 1. Leave **Let the assistant make decisions** on (it is on by default before step 3) and create a
   code. The ready message asks the assistant to build the ontology with the user.
2. The assistant calls `open_session` with the code, then `get_build_status`, and for each step from the current one:
   `get_step`, `submit_decision` for every item, `complete_step`. In step 4 `check_metric` shows a definition's value first.
3. The app shows every decision live (a `decision` event on the session's agent feed): the step list, the graph and
   the decision card update, and the card says **Decided by your assistant**. The user can change any decision.
4. Once step 3 is completed, `get_ontology`, `find_paths` and `run_query` work as usual.

| Tool | Input | Output |
|---|---|---|
| `get_build_status` | `context` | the six steps with their status, the current step, `next` |
| `get_step` | `context`, `step` (classifyTables, nameConcepts, defineRelationships, defineMetrics) | what to decide, and per item: its id, the database's facts (a table's rows, columns and keys; a relationship's tables and columns; a metric's tables and choices), the current decision, the rules' suggestion with its rule code and reasons |
| `submit_decision` | `context`, `step`, `item`, `decision` (only the fields of the step: `role`; `label`, `description`, `synonyms`; `name`, `direction`, `characteristics`, `inferChain`, `inverse`, `defineValueClasses`; `label`, `grain`, `expression`, `format`) | the decision as recorded, whether it matches the suggestion, how many items are left |
| `check_metric` | `context`, `grain`, `expression` | the value and the query, or why it cannot be computed |
| `complete_step` | `context`, `step` | the next step to work on |

- `submit_decision` and `complete_step` are the only tools that are not read-only (`readOnlyHint: false`); none is
  destructive: every decision can be changed again, by the assistant or in the app.
- Decisions go through the same validation as the user's answers. A wrong field comes back as `agent.invalidDecision`
  with the reason (for example `role must be concept, linkTable or valueList`).
- They are recorded with their own provenance, `ttm:AgentDecided`, and are not scored: the score is about the user's
  own first answers.
- The assistant sees the rules' suggestion but not the walkthrough's notes on the samples, which are the expected
  answers (Auto mode in the app applies those).
- A code without building answers `agent.readOnlyCode` to the build tools. Creating a new code closes the contexts of
  the old one at once, so what it allowed ends with it.
- Build calls have their own window per context (`Mcp:BuildsPerContextPerMinute`, 150), since a sample takes a few dozen
  decisions in a row.

## What the user sees

- **Samples:** `watchUrl` (`/watch/{id}`) opens a read-only page with the ontology graph, the agent's questions and, for
  the selected one, the same trace as in the app: concepts, the path in the graph, SQL and result. The watch id is random,
  separate from the context id, and expires with the context (24 hours).
- **Own session:** the questions appear in step 5 as they run (server-sent events), marked *asked by your assistant*, and open
  in the answer card. They join the session's history, so Break it can use them too.

## Connection codes

- Created in the *Ask your AI assistant* panel (*Create a connection code*); *Let the assistant make decisions* sets whether it also allows building. 16 random bytes (22 characters), shown once, kept only in the page's
  memory. The server stores only the SHA-256 hash: `agent-codes/{hash}.json` next to the sessions, and the hash in the
  session.
- A code is not the session id: it cannot open the session in a browser. Through the tools it reads and queries, and it
  makes decisions in steps 1 to 4 only if it allows building.
- Creating a new code revokes the old one; *Revoke* ends it at once, and open contexts of that session answer
  `agent.codeInvalid` from then on. A code ends with its session (24 hours).
- No tool output, link or log contains the code or the session id (an integration test checks the outputs and the logs).

## What the tools return, and what they never return

| Returned | Never returned |
|---|---|
| Ontology facts: names, descriptions, tables, columns, joins, metric definitions, walkthrough notes | Other sessions' data |
| Values of lists of values and the 5 most frequent values of a column (from the profile) | The session id or the code |
| Up to 50 rows of a query, each value cut at 200 characters | File paths, server settings, keys, stack traces |

For an uploaded database this means the user's own data goes to the user's own assistant account; the box says so.
Database values can contain text that looks like instructions; the tool descriptions say values are data, and the
damage is limited because the tools only read that context's data.

## Limits

claude.ai connectors reach the server from a few Anthropic addresses, so a limit per address would make every claude.ai
user share one quota. The limits are therefore per MCP session and per context, with server-wide ceilings; the
per-address limit is only a high safety net.

| Limit | Default | Setting |
|---|---|---|
| Tool calls per MCP session per minute | 120 | `Mcp:CallsPerSessionPerMinute` |
| Contexts opened per MCP session per minute | 10 | `Mcp:OpensPerSessionPerMinute` |
| Queries per MCP session per minute | 30 | `Mcp:QueriesPerSessionPerMinute` |
| Tool calls per context per minute | 60 | `Mcp:CallsPerContextPerMinute` |
| Queries per context per minute | 15 | `Mcp:QueriesPerContextPerMinute` |
| Contexts opened per minute, server-wide | 120 | `Mcp:GlobalOpensPerMinute` |
| Queries per minute, server-wide | 600 | `Mcp:GlobalQueriesPerMinute` |
| Open contexts, server-wide | 500 | `Mcp:MaxContexts` |
| Requests to `/mcp` per address per minute (safety net) | 3000 | `Mcp:RequestsPerAddressPerMinute` |

The MCP session is the `Mcp-Session-Id` header. Clients on the 2026-07-28 protocol revision or later have no MCP
sessions (the revision removed them); for them the context, which each conversation opens, is the unit, and the
server-wide ceilings still apply. A refused call returns `agent.rate` (or `agent.busy` for a ceiling) and costs nothing.
An integration test shows that two MCP sessions from the same address do not use up each other's quota.

## Origin

A request without an `Origin` header is accepted (server-to-server calls such as claude.ai connectors, and desktop
clients). A request with an `Origin` must match `Mcp:AllowedOrigins` (default `https://claude.ai`, `https://claude.com`),
otherwise it gets 403, so a web page cannot drive the tools from a visitor's browser.

## Usage counts

Opening a context, the kind of client and the outcome of each query are counted anonymously by day; see
[operations.md](operations.md#usage-counts). Nothing that identifies a person or a conversation is kept.

## Settings

Besides the limits: `Mcp:Enabled` (false removes `/mcp` and refuses new codes), `Mcp:ContextLifetime` (default 24 hours),
`Mcp:PublicBaseUrl` (the address used in watch links; empty means the address the request came to).

## Checking it by hand

```bash
curl -s -X POST http://localhost:8080/mcp \
  -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
  -H 'MCP-Protocol-Version: 2025-11-25' \
  --data '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"curl","version":"1"}}}'
```

The response carries `Mcp-Session-Id`; send it with `notifications/initialized`, `tools/list` and `tools/call`.

## Code

| Part | Where |
|---|---|
| Tools without the transport, limits, contexts, live feed | `src/TablesToMeaning.Application/Agent` |
| Sample worlds, connection codes | `src/TablesToMeaning.Infrastructure/Sessions/SampleAgentWorlds.cs`, `FileAgentConnectionStore.cs` |
| MCP endpoint, tool descriptions, Origin check | `src/TablesToMeaning.Api/Mcp` |
| Codes, live answers, watch page API | `src/TablesToMeaning.Api/Endpoints/AgentEndpoints.cs` |
| Assistant box, start page, watch page and example | `web/src/components/AssistantPanel.tsx`, `LandingPage.tsx`, `WatchView.tsx` |
