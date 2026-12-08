# How it works: technical

[Türkçe](how-it-works.tr.md) · English

This page explains what happens behind each step of the app: what the server computes, which parts are rules and
which parts are an AI model, and what each step produces. It is meant for readers who know a little SQL but have not
built an ontology before. For how the code is organised see [architecture.md](architecture.md).

## The whole pipeline

```mermaid
flowchart TD
    DB[("SQLite database<br/>(sample or upload)")] --> READ["Read the schema<br/>and profile the values"]
    READ --> FK["Find undeclared<br/>foreign keys"]
    FK --> S1["1 · Classify tables<br/>concept / link table / list of values"]
    S1 --> S2["2 · Name concepts<br/>labels and synonyms"]
    S2 --> S3["3 · Define relationships<br/>direction, functional, chain, inverse"]
    S3 --> ONT[["Ontology (OWL)"]]
    S3 --> KG["Knowledge graph<br/>R2RML → triples → rules → SHACL"]
    S3 --> S4["4 · Certify metrics<br/>grain + SQL expression"]
    S4 --> ONT
    ONT --> Q["5 · Ask a question<br/>words → concepts → path → SQL"]
    Q --> GUARD["SQL guard<br/>read-only, 2 s, 500 rows"]
    GUARD --> ANS["Answer with its trace"]
    DB -. "CREATE TABLE only" .-> SO["Schema-only answer<br/>(for comparison)"]
    KG --> WHY["Data view and “Why?”"]
    ONT --> BRK["6 · Break it<br/>change a decision, run again"]
```

In one sentence: tables become an **ontology** (what the data means), the ontology and the rows become a
**knowledge graph** (the data as linked facts), and an AI agent uses the ontology to write **SQL** that runs on the
real data.

## Words used on this page

| Word | Meaning here |
|---|---|
| Ontology | A description of what the data means: the business concepts, their names, how they relate and how numbers are calculated. Written in OWL. |
| OWL, RDF, Turtle | OWL is the W3C language for ontologies. It is stored as RDF: facts of three parts (subject, property, object), called triples. Turtle is a readable text format for RDF. |
| R2RML | The W3C language for saying how rows of a SQL table become RDF triples. |
| SHACL | The W3C language for rules the data should follow ("every flight has exactly one aircraft"). |
| Knowledge graph | The rows of the database as triples, plus the triples that rules infer from them. |
| Grain | For a metric: the table whose rows it counts once each. |

<a id="step-1"></a>

## Step 1: Classify tables

**Before the step.** When a database is opened, the server reads every table's columns, types and keys, and profiles
the values of each column: the share of empty values, the number of distinct values, the most frequent values and
patterns such as dates, e-mail addresses or three-letter codes. Then it looks for **foreign keys that were never
declared**: a column whose name matches another table's key (`CRW_MBR.ARL_CD` → `ARL.ARL_CD`) and whose values are
found in that key. Each guess carries its evidence (a reason code with numbers), which the app shows.

**The step.** Rules propose a role for each table:

| The table has | Proposed role | In the ontology |
|---|---|---|
| A primary key made of exactly two foreign keys and no other column | Link table | A relationship between the two concepts (many-to-many) |
| One text column, no outgoing foreign keys, and other tables point to it | Value list | A SKOS concept scheme; each row a `skos:Concept` |
| Anything else | Concept | An OWL class (`owl:Class`) |

You decide first; then you see the suggestion and its reason. In Explore, the walkthrough explains the expected
answer.

**Output:** the first version of the ontology (download it in Turtle from "Behind the scenes" or from Export).

<a id="step-2"></a>

## Step 2: Name concepts

Each concept is an OWL class. Your answer becomes its labels:

- the name → `rdfs:label` (for example *Flight Leg*),
- the description → `rdfs:comment`,
- other names → `skos:altLabel` (for example *sector*, *leg*).

The rule suggestion splits the table name into words and makes the last one singular (`InvoiceLine` → *Invoice
Line*). Cryptic names such as `FLT_LEG` need you or the walkthrough. Names matter later: in step 5 the AI agent links
the words of a question to exactly these labels, so a missing synonym is a word the agent cannot link.

**Output:** the ontology with names.

<a id="step-3"></a>

## Step 3: Define relationships

Each foreign key or link table becomes an **OWL object property** with a domain (where it starts) and a range (where
it points). What you mark adds statements to the ontology:

| You mark | In the ontology | Effect |
|---|---|---|
| A name such as `reportsTo` and a direction | `owl:ObjectProperty` with `rdfs:domain` and `rdfs:range` | The agent can follow it in a join |
| Functional (one value per row) | `owl:FunctionalProperty` | A SHACL check: at most one value. In OWL a functional property is not a check (two values would be read as the same individual), and the reasoner does not use it |
| A name for the reverse direction | `owl:inverseOf` | The reasoner adds the reverse links |
| Chain (transitive) | A separate transitive property (`reportsToChain`) that the relationship is a sub-property of (`rdfs:subPropertyOf`) | The reasoner adds the indirect links (a reports to b, b to c → a reportsToChain c) to the chain property; the relationship itself keeps meaning the direct link and can stay functional. In OWL 2 DL a property cannot be both functional and transitive |
| A class for each value (short lists only) | `owl:hasValue` classes | For example *Aircraft (In maintenance)* |

**When the step is completed, the knowledge graph is built** in the background:

1. **R2RML mapping.** Every concept table gets a triples map: each row becomes an individual
   (`…/data/CrewMember/10003`), each column a literal, each foreign key a link.
2. **Materialization.** The mapping runs on the database and produces the triples (Aero: about 32,000).
3. **Reasoning.** A rule engine runs a subset of OWL 2 RL (sub-properties, sub-classes, domain, range, inverse,
   transitive, symmetric, `hasValue`) until nothing new appears. Each rule also has a readable SPARQL definition, and a
   test checks that both give the same result. Every inferred triple remembers its rule and its premises.
4. **SHACL validation.** Shapes come from the schema (`NOT NULL`, types, foreign keys, functional) and from the data
   (a column filled in 95% of rows, a pattern 95% of values follow). A relationship to a value list also checks that
   its value is in that list (`skos:inScheme`). The quality report lists the violations.

The **Data** view of the graph shows these individuals; a dashed line is an inferred link. "Why?" shows the rule and
the premises: which table, row and column, and which of your step 3 decisions.

**Output:** the ontology with relationships, the R2RML mapping and the SHACL shapes.

<a id="step-4"></a>

## Step 4: Certify metrics

A metric is an aggregate SQL expression with a grain, for example the on-time departure rate of the airline sample:
`100.0 * SUM(CASE WHEN FLT_LEG.DLY_MIN < 15 THEN 1 ELSE 0 END) / COUNT(*)` at the grain `FLT_LEG`.

- You never write joins. From the grain table the server follows many-to-one relationships to every table the
  expression uses; two equally short ways to the same table make the expression ambiguous, and it is refused.
- The composed query runs through the SQL guard and must return exactly one number. **Check** shows it before
  anything is saved.
- A certified metric is stored in the ontology as a `ttm:Metric` with its expression, grain and format.

In step 5 the agent writes a placeholder for the metric (`{{metric:on-time-performance}}`), and the server puts in exactly the
certified expression. The agent therefore never guesses what "on time" means; on the airline sample this is where the
ontology wins over the schema alone (see [query-evaluation.md](query-evaluation.md)).

**Output:** the ontology with metrics.

<a id="step-5"></a>

## Step 5: Ask questions

```mermaid
flowchart LR
    Q["Question"] --> L["1 · Link words to<br/>ontology elements<br/>(model, JSON)"]
    L --> C{"2 · Everything<br/>covered?"}
    C -- no --> N["No SQL:<br/>names the missing concept"]
    C -- yes --> P["3 · Shortest paths<br/>in the ontology graph<br/>(no model)"]
    P --> S["4 · One SELECT<br/>(model, JSON)"]
    S --> G["5 · SQL guard<br/>+ up to 2 repairs"]
    G --> R["Result and trace"]
```

This is how the ready-made answers were produced, with the walkthrough's ontology. The app's interface has no box for
a question of your own: you ask it with your AI assistant over MCP (below), which does the model's stages itself.

1. **Linking (model).** The model gets the ontology's elements with their ids and links the phrases of the question to
   them. It answers in JSON only.
2. **Coverage check (rules).** If an essential phrase has no element, no SQL is written and the answer says what is
   missing.
3. **Path planning (rules).** Shortest paths between the linked concepts in the ontology graph. More than one equally
   short path means the question is ambiguous; all are shown to the model.
4. **SQL (model).** The prompt holds only the relevant part of the ontology: the concepts with their tables, the
   attributes with their columns, the joins, the paths and the metric placeholders. The model returns one SELECT with
   a short explanation, in JSON.
5. **Guard.** The query runs on a read-only copy of the database: one statement, only allowed tables and functions,
   2 seconds, 500 rows. If it fails, the model is told why, at most twice.

The question is marked as a question and values from the database as data, so the model treats them as text, never as
instructions.

**Schema-only comparison.** The same question is also answered with only the `CREATE TABLE` statements (stages 1–3
skipped). The difference between the two answers is what the ontology adds.

**Questions of your own: with your AI assistant (MCP).** Your assistant (claude.ai, Claude Desktop, VS Code, Cursor,
Claude Code and others) does stages 1 and 4 itself through the app's tools: it reads the ontology (`get_ontology`), asks for the paths (`find_paths`, the same
planner as stage 3) and sends one SELECT (`run_query`), which runs through the same guard. The server calls no model.
See [mcp.md](mcp.md).

**Ready-made questions** were answered once this way with the walkthrough's ontology, and their traces are stored. In
your session the stored SQL runs again on your copy of the database, so they need no model. The list marks the questions
where only the answer with the ontology was right in the latest measurement ([query-evaluation.md](query-evaluation.md)).

<a id="step-6"></a>

## Step 6: Break it

A change (for example "count every delay as late") is applied to a copy of your decisions. The ontology is rebuilt from
the schema and those decisions, and the same question runs before and after. When only a metric changed, the stored
query is expanded again with the new definition, without a model. A change that needs a new query is not run in the
app: try a prepared change, or keep the change and ask again with your AI assistant. Decisions after the changed one are marked for
review, because every step is computed from the ones before it.

<a id="rules"></a>

## The rules' codes

The app tags each rule suggestion with the code of the rule that produced it.

| Code | Step | The rule |
|---|---|---|
| C1 | 1 | The primary key is exactly two foreign keys and there is no other column: link table. |
| C2 | 1 | One text column, no outgoing foreign key, other tables refer to it: value list. |
| C3 | 1 | Anything else: concept. |
| N1–N4 | 2 | Split the table name into words (N1), make the last one singular (N2), capitalize each word but keep short all-caps words such as ID (N3), and offer the raw table name as a synonym when it differs (N4). |
| R1 | 3 | Name: strip an Id/ID/_id/Key suffix and prefix "has", otherwise keep the column name in camelCase. |
| R2 | 3 | Direction: the foreign key's direction. |
| R3 | 3 | Functional: a foreign key that does not reference its own table holds one value per row. |
| R4 | 3 | Chain: a foreign key that references its own table is proposed as a chain (transitive), not functional. |
| R5 | 3 | Link table: a many-to-many relationship from the first key's target to the second, named "has" + the target's label, with no characteristics. |
| R6 | 3 | Value list target: the range is the list's concept scheme. No inverse name is proposed. |
| MT1 | 4 | Revenue: price × quantity summed over the first concept table that has both (times 1 − discount when there is a discount column). |
| MT2 | 4 | Units sold: the quantity summed. |
| MT3 | 4 | Average order value: revenue divided by the number of distinct parent rows (InvoiceLine → Invoice). |
| MT4 | 4 | Utilization: a count column divided by a capacity column reached through many-to-one relationships. |
| MT5 | 4 | On time: the share of rows less than 15 minutes late, on a column that holds a delay in minutes (the industry's D15/A15). |
| MT6 | 4 | Average delay: the average of that column over all rows. |

## What the AI model does, and what it never does

| The model does | The model never does |
|---|---|
| Suggests roles, names and relationships when a provider is configured (Build only; Explore replays stored suggestions) | Writes RDF, Turtle, R2RML, SHACL, DDL or code |
| Links the words of a question to ontology elements | Sees more of the ontology than the question needs |
| Writes one SELECT for a question | Runs anything itself: the server runs the query through the guard |

Every model answer is JSON checked against a schema; the server builds every artifact itself. The terms of its own
vocabulary (`ttm:`, for provenance, sources and metrics) are listed in [vocabulary.md](vocabulary.md).

## Where it is in the code

| Part | Project / folder |
|---|---|
| Rules of the steps, the ontology model, reason codes | `src/TablesToMeaning.Domain` (`Guided/Rules`) |
| The steps, the knowledge graph and question services | `src/TablesToMeaning.Application` |
| SQLite: schema, profiles, foreign key inference, SQL guard, materialization | `src/TablesToMeaning.Infrastructure` |
| RDF: Turtle, R2RML, SHACL, rules, export (dotNetRdf) | `src/TablesToMeaning.Infrastructure.Semantics` (rules in `Rules/*.rq`) |
| The web app | `web/src` |

More detail: [knowledge-graph.md](knowledge-graph.md) (metrics, mapping, rules, SHACL), [querying.md](querying.md)
(questions, Break it), [llm-providers.md](llm-providers.md) (what is sent to a model).
