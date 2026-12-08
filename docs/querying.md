# Questions, ablation and Break it

Step 5 answers questions about the data and shows how the ontology was used. Step 6 changes a decision on purpose and
runs the same question again. Everything runs on the session's own copy of the database, read-only, through the SQL
guard.

## How a question is answered

1. **Concept linking (model).** The model gets the ontology's elements with their ids (concepts, attributes,
   relationships, certified metrics, classes defined by a value, values of short lists) and links the phrases of the
   question to them. Phrases it cannot link are returned as unlinked; an essential one means the ontology does not
   cover the question.
2. **Coverage check (deterministic).** When an essential phrase has no element, or nothing in the question matches
   the ontology, no SQL is written and the answer names the missing concept.
3. **Path planning (deterministic).** Shortest paths in the ontology graph from the first linked class (a metric's
   grain when a metric is linked) to the others. Relationships from foreign keys and link tables are edges in both
   directions. The number of equally short paths is reported; more than one means the question is ambiguous. Then
   every equally short path is listed (up to four), in the prompt with the joins of each and the concepts on it, so the
   model chooses the one the question means. After the query runs, the trace shows the path whose tables the query
   reads; when its tables fit more than one, the trace lists them all.
4. **SQL generation (model).** The prompt holds only the relevant part of the ontology: the involved concepts with
   their tables, their attributes with their columns, relationships with the joins that implement them (transitive
   ones marked), the planned paths, the linked metrics as macros, values of short lists and walkthrough notes on the
   data. The model returns JSON with one SELECT statement and a short explanation.
5. **Guard and repairs.** Metric macros are expanded, the query runs through the SQL guard, and up to two repair rounds
   tell the model what went wrong (a macro that cannot be expanded, a column that does not exist, a function that is
   not allowed).

The question is wrapped in `<question>` and values from the database in `<data>`; the system prompts say to treat both
as text, never as instructions. The model never writes DDL or code: only one SELECT, inside a JSON answer.

The **schema-only** condition (the ablation) skips steps 1–3: the model gets the database's CREATE TABLE statements
(declared foreign keys included, no sample values) and the same rules, guard and repair rounds.

## Metric macros

A query writes `{{metric:revenue}}` where the revenue value goes. The server replaces it with the certified expression,
qualified with the aliases the query gives its tables (`InvoiceLine il` turns `InvoiceLine.UnitPrice` into
`il.UnitPrice`). The metric's grain table and the tables its expression uses must each be read exactly once in FROM or
JOIN; otherwise the macro is refused and the model is told why. Because the definition lives only in the ontology, a
changed metric is expanded again into the same query without asking a model.

## SQL guard

Generated queries run like every other query of the application (see [knowledge-graph.md](knowledge-graph.md#sql-guard)),
with these additions for step 5:

- `WITH RECURSIVE` is allowed, so chains such as a reporting line can be followed to any depth. Reads of a common table
  expression the query defines are allowed; reads of tables are still limited to the allowed ones.
- The guarded connection keeps a small page cache (8 MiB) and writes temporary data to disk. An endless recursion
  therefore cannot grow memory before the timeout (2 seconds) stops it; a test checks both the timeout and SQLite's
  memory high-water mark.
- `like`, `instr`, `replace` and `iif` are allowed in addition to the earlier functions.

## Explore without a model

`samples/{id}/questions.json` lists 5–8 ready-made questions per sample with their gold SQL, one question the ontology
does not cover, and two prepared Break it scenarios. `samples/{id}/precomputed/queries.json` holds, for each question,
the trace with the ontology and the schema-only trace, computed once with the walkthrough's decisions.

When a ready-made question is asked, no model is called. The trace records a fingerprint of every ontology element it
relied on (the parts that decide which SQL is right: a class's label, table and role; an attribute's column; a
relationship's name, ends, source and characteristics; a metric's expression and grain):

| The session's ontology | What is shown |
|---|---|
| Same elements as the walkthrough's | The precomputed trace; its query runs again on the session's database |
| Only metric definitions differ | The precomputed query, expanded again with the session's metrics (no model) |
| Anything else differs | The precomputed trace, marked "prepared with the walkthrough's ontology" with the differing elements, and an offer to ask again with the session's ontology (needs a model) |

Fingerprints hold definitions, not IRIs (a value's IRI is written relative to the ontology's namespace), so another
`Ontology:BaseIri` leaves the precomputed traces current. After a change to how fingerprints are computed, the stored
ones are recomputed without a model: `dotnet run --project tools/TablesToMeaning.SampleBuilder -- refresh-fingerprints`.
In Explore, Auto mode applies the walkthrough's answers, so after Auto mode every ready-made answer is current (a test
checks all three samples).

Ready-made questions also show whether the answer matches the gold query: every gold column must match a column of
the result (extra columns are allowed), rows match as a multiset, numbers within 1e-4 relative or 0.005 absolute.

## Free-text questions

The app's interface has no box for free text: a question of your own goes through the user's AI assistant over MCP
([mcp.md](mcp.md)). The `/query` endpoint still answers free text for scripts and self-hosted instances, with a model:

- **A key the user brings.** Sent in the `X-Llm-Api-Key` header of that request only; never stored or logged. It does
  not count against any quota.
- **The server's model, within a daily quota.** Off by default (`QueryQuota:Enabled=false`). When it is on, each client
  address gets `PerIpPerDay` questions per day (default 3) and the server answers at most `GlobalPerDay` questions per
  day in total (default 30). One question (linking, SQL, up to two repairs, and the schema-only comparison) counts once;
  a question the provider fails to answer is given back.

To turn the quota on (for example on Railway):

1. Set the provider: `Llm__Provider=Anthropic`, and `ANTHROPIC_API_KEY` as a service variable (never in a file).
2. **Give that key a monthly spend limit in the Anthropic Console.** The quota limits questions, not dollars; the
   Console limit is the hard stop if something goes wrong.
3. Set `QueryQuota__Enabled=true` and, if needed, `QueryQuota__PerIpPerDay` and `QueryQuota__GlobalPerDay`.
4. Tell the app which proxy it sits behind, so the client address comes from `X-Forwarded-For` only when that proxy
   sent it: `ForwardedHeaders__KnownNetworks__0=<proxy CIDR>` (or `ForwardedHeaders__KnownProxies__0=<address>`). By
   default only loopback is trusted, so a client cannot choose its own address. On Railway, whose edge addresses are
   not fixed, see [operations.md](operations.md#hosting-on-railway) (`TrustAllProxies` with `X-Real-IP`, and the
   spoofing check after deploying).

Client addresses are never stored: the counters keep an HMAC of the address with a key made at random each day. The
counters live in memory and start again when the process restarts (acceptable for a single-instance demo).

With Sonnet 5.5 a free-text question costs about $0.03–0.05, at most about $0.10 with every repair round. With the
default global limit of 30 questions a day, the worst case is about $3 a day.

## Break it

**Step 6 (what-if).** Pick a prepared scenario of a ready-made question, or a question asked in step 5 and one element
its answer depends on (a metric, a relationship, a concept), and change it. The change is applied to a copy of the
session's decisions; the session is not changed until the user keeps it. The answer shows the same question before and
after: both queries with their differences, both results, whether each matches the gold answer, the ontology elements
the change affects, and what the change does to later decisions.

| The change | After |
|---|---|
| A prepared scenario, and the session's answer is the precomputed one | The precomputed scenario trace (no model) |
| Does not touch the elements the answer relies on | The same query, run again (no model) |
| Only metric definitions | The same query, expanded again (no model) |
| Anything else | Not run in the app: the user tries a prepared change, or keeps the change and asks again through their assistant (the API can still answer with a model) |

**Steps 1–4 (keep the change).** Completed steps stay editable. A changed decision rebuilds the ontology from all
decisions, computes the metric values again, rebuilds the knowledge graph, and marks later items:

| Mark | When |
|---|---|
| Dropped | The item no longer exists (a table became a link table, so its name and foreign keys go); its decision is removed |
| Added | The change created the item (a new link table relationship); it waits for an answer |
| Review | A table it depends on was classified differently, or a metric no longer computes |
| Updated | A concept it refers to was renamed; names and IRIs followed automatically |

A mark stays until the item is answered again or the user keeps it as it is ("Still correct"). First-answer scores do
not change.

## Precompute and evaluation

```bash
# the estimate, without calling the model
dotnet run --project tools/TablesToMeaning.SampleBuilder -- precompute-queries --sample aero --dry-run

# record the SHA-256 of every questions.json (with its predictions) before the run; written once
dotnet run --project tools/TablesToMeaning.SampleBuilder -- record-predictions

# the real runs (costs money; needs ANTHROPIC_API_KEY in the shell that runs it)
scripts/precompute-queries.sh

# the ablation table, from the stored traces (no model)
dotnet run --project tools/TablesToMeaning.SampleBuilder -- evaluate-queries
```

`scripts/precompute-queries.sh` runs claude-sonnet-5-5 once per question and condition for each sample. It writes
`precomputed/queries.json` (shown by the Explore path, with the scenario traces that need a model) and the evaluation
file. Each run refuses to start above its `--max-cost` ($1.50) and stops when the actual cost passes it; the script
stops before a run that could exceed `BUDGET_USD` (default $5). `--repeats` and `--model` remain available for a more
precise measurement later.

Estimated cost (the dry run's numbers, which err high): about $0.70–0.76 per sample, about $2.20 in total.

With one run per question the ablation is less certain: a single answer can be right or wrong by chance, so the report
says so, and a difference of one question may be noise.

`docs/query-evaluation.md` explains how the ablation is measured and how to read it. It keeps the recorded hashes and
checks the questions files against them each time it is written, keeps the first measurement (prompt `m5-v1`) next
to the current one, compares round-2 results with their predictions, and keeps its hand-written Findings section. The gold queries contain the
walkthrough's business definitions; the ontology condition has access to them and the schema-only condition does not,
so the difference shows the value of having those definitions available, not how clever the model is.

## API

| Method | Path | |
|---|---|---|
| GET | `/api/sessions/{id}/questions` | Ready-made questions, scenarios, free-text status, questions asked so far |
| POST | `/api/sessions/{id}/query` | `{ questionId \| question, ablation, regenerate }` → answer with traces |
| POST | `/api/sessions/{id}/break` | `{ questionId \| askedId, scenarioId, changes }` → before, after, marks |
| POST | `/api/sessions/{id}/steps/{step}/marks/{targetId}/dismiss` | Keep a marked decision as it is |

Configuration: `QueryQuota:Enabled`, `QueryQuota:PerIpPerDay`, `QueryQuota:GlobalPerDay`,
`ForwardedHeaders:TrustAllProxies`, `ForwardedHeaders:ForHeaderName`, `ForwardedHeaders:KnownNetworks`,
`ForwardedHeaders:KnownProxies` in `appsettings.json`.
