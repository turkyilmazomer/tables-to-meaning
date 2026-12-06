# Metrics and the knowledge graph

Step 4 certifies metric definitions. Once step 3 is completed, the server also builds the session's knowledge graph in
the background: an R2RML mapping, SHACL shapes, the materialized data, rule-based inferences and a quality report.
Everything here runs on the session's own copy of the database, read-only.

## Step 4: metrics

A metric answer has a label, an optional description, a **grain** (the table one row of which is counted once), an
aggregate SQL **expression** and a display format (`Number`, `Currency`, `Percent`, `Minutes`).

- Columns are written as `Table.Column`; names with spaces are quoted (`"Order Details".Quantity`). An unqualified
  column is refused.
- Joins are never written by hand. From the grain table the server follows many-to-one relationships (foreign keys
  between tables that are not link tables) to every other table the expression uses. Two shortest paths to the same
  table (for example a flight's departure and arrival airport) make the expression ambiguous, and it is refused.
- The composed query `SELECT (expression) AS value FROM grain LEFT JOIN … LIMIT 2` runs through the SQL guard and must
  return exactly one number. **Check** shows the value and the query before anything is saved.
- An answer matches the walkthrough (or, without one, the rule suggestion) when its grain is the same and its value on
  this database is the same within a relative tolerance of 0.0001. Two different expressions that compute the same
  number at the same grain both match.
- In Explore, each walkthrough item lists `alternatives`: the tempting definitions its explanation discusses. The card
  offers them with the expected definition as choices (values hidden until the answer is submitted). In Build, the card
  offers the rule's definition to confirm or edit.
- **Add metric** adds a metric of the user's own (`custom-1`, `custom-2`, …, at most ten). It is certified and added to
  the ontology like the others but not scored. When no rule applies, the step says so and suggests Add metric.
- Certified metrics become `opg:Metric` individuals in the ontology with their expression, grain, format, value and the
  attributes they use (`opg:usesProperty`).

Rules (deterministic; there are no AI suggestions for step 4):

| Rule | Proposes |
|---|---|
| MT1 | Revenue on the first concept table with a price-like and a quantity-like column: `SUM(price * quantity)`, times `(1 - discount)` when a discount column exists |
| MT2 | Units sold: `SUM(quantity)` on the same table |
| MT3 | Average order value: MT1 divided by the distinct values of the reference to the table the line table is named after (InvoiceLine → Invoice, Order Details → Orders) |
| MT4 | Utilization: a count column summed, divided by a capacity column reachable through many-to-one relationships (aero: load factor) |
| MT5 | On-time rate on a column whose name says delay and minutes: share of rows less than 15 minutes late |
| MT6 | Average of the same delay column |

## SQL guard

`ISqlGuardedExecutor` runs every query the application composes (metric checks, enumeration values, materialization)
and the generated SQL of step 5 ([querying.md](querying.md)). It does not parse SQL to decide what is safe:

- a separate connection per query, opened read-only with `immutable=1`;
- the statement is prepared with `sqlite3_prepare_v2`; if anything but whitespace or comments follows it, the query is
  refused (Microsoft.Data.Sqlite would otherwise run every statement in the text);
- while it is prepared, SQLite's authorizer allows only `SELECT`, reads of the allowed tables and these functions:
  `count`, `sum`, `total`, `avg`, `min`, `max`, `round`, `abs`, `coalesce`, `ifnull`, `nullif`, `strftime`, `date`,
  `datetime`, `julianday`, `lower`, `upper`, `length`, `substr`, `trim`, `like`, `instr`, `replace`, `iif`, and
  `WITH RECURSIVE`. Writes, `PRAGMA`, `ATTACH`, other tables and other functions are denied, and the message names what
  was denied;
- the connection keeps a small page cache and writes temporary data to disk, so a runaway recursion cannot grow memory
  before the timeout stops it;
- a progress handler stops the query at the timeout (2 seconds for interactive queries, 60 seconds per
  materialization query);
- at most 500 rows are returned (materialization streams instead).

## R2RML mapping

The mapping is built as a model and written as W3C R2RML (`mapping.ttl`); the materializer executes the same model, and
a test reads the Turtle back to check that both describe the same triples maps.

- Individuals are `{namespace}data/{Class}/{key}`; composite keys are joined with `;`, tables without a primary key use
  `rowid`. Key values are made IRI-safe as R2RML templates do.
- Every concept or enumeration table gets a triples map: the class (or `skos:Concept`, `skos:inScheme` and
  `skos:prefLabel` for enumerations), one literal per column except BLOBs, and one IRI per forward relationship.
- Relationships use IRI templates filled from the foreign key's own columns, not joins: a dangling reference stays
  visible as an IRI without a type, which SHACL reports.
- Reverse relationships and link tables get their own triples maps.
- Text dates are normalized to `xsd:date`/`xsd:dateTime` lexical forms in an R2RML view (`rr:sqlQuery`); a value that is
  not a date is kept as it is, so it shows up as a datatype violation instead of disappearing.
- Inverse and chain properties are not mapped; the reasoner infers them.

## SHACL shapes

One node shape per class (enumerations are targeted through the subjects of their key property, because all their
members are `skos:Concept`). Every constraint is its own property shape with its severity and its source
(`opg:constraintSource`), so each finding says where its rule comes from.

| Source | Constraint | Severity |
|---|---|---|
| `NOT NULL` column | `sh:minCount 1` | Violation |
| Declared type | `sh:datatype` | Violation |
| Foreign key or relationship | `sh:class` (`skos:Concept` for enumerations) | Violation |
| Functional (step 3) | `sh:maxCount 1` | Violation |
| `UNIQUE` index on a column that is not the key | SPARQL-based constraint | Violation |
| Filled in at least 95% of rows, not declared `NOT NULL` | `sh:minCount 1` | Warning, inferred from data |
| At least 95% of values follow a pattern (email, date, country code, three-letter code) | `sh:pattern` | Warning, inferred from data |
| No negative value when profiled | `sh:minInclusive 0` | Info, inferred from data |

The quality panel labels the last three "Inferred from data" and adds: "This rule was inferred from 95% of the data;
missing values may have a real meaning." A walkthrough can explain a finding with `qualityNotes` (Northwind explains
the 21 orders without a shipped date: they are open orders).

Validation runs on the materialized triples only. An inferred type from `rdfs:range` would make a dangling reference
look like a valid member of the target class and hide the finding the foreign key shape exists for.

## Reasoning

An OWL 2 RL subset, run in rounds until a round adds nothing:

| Rule | Meaning |
|---|---|
| `prp-spo1` | `rdfs:subPropertyOf`: a link of the sub-property is a link of the property |
| `scm-spo` | `rdfs:subPropertyOf` is transitive |
| `cax-sco` | `rdfs:subClassOf`: a member of the subclass is a member of the class |
| `scm-sco` | `rdfs:subClassOf` is transitive |
| `prp-dom` | `rdfs:domain`: the subject gets the domain class |
| `prp-rng` | `rdfs:range`: an IRI object gets the range class |
| `prp-inv1`, `prp-inv2` | `owl:inverseOf`, both directions |
| `prp-trp` | `owl:TransitiveProperty` (no links from an individual to itself) |
| `prp-symp` | `owl:SymmetricProperty` |
| `cls-hv1`, `cls-hv2` | `owl:hasValue` classes: members have the value; things with the value are members |

`owl:hasValue` classes come from step 3: a relationship to an enumeration with at most six values can "Define a class
for each value" (aero: Aircraft (Active), Aircraft (In maintenance), …). Their IRIs are the two labels in PascalCase
without brackets or spaces (`:AircraftActive`, `:AircraftInMaintenance`); the readable label keeps the brackets.

The rules run as C# over an indexed in-memory triple set. Each rule's readable definition is a SPARQL query in
`src/OntologyPlayground.Infrastructure.Semantics/Rules/{id}.rq`; "Why?" shows it, and an equivalence test runs every
rule both ways on small graphs and requires the same conclusions. The SPARQL queries are not the engine: dotNetRdf's
in-memory SPARQL engine needed more than ten minutes for Chinook, while the C# rules build the whole Chinook graph
(materialization, reasoning and validation) in about ten seconds.

Every inferred triple keeps its rule, parameters (for example `property`) and premises. A premise is asserted (traced to
its table, row key and column), part of the ontology (traced to the step 3 decision behind it) or inferred (with its
own explanation). Explanation texts are not sent by the server: the UI builds them from the rule id and parameters
(`rule.prp-trp.explanation` in the resources).

## The triple limit

The knowledge graph holds at most 200,000 triples (`KnowledgeGraph:MaxTriples`): the ontology, the materialized and
the inferred triples together. The limit is checked three times:

1. before materializing, from row counts and the profiles' null ratios; above the limit nothing is materialized and the
   user is told;
2. while materializing, which stops at the limit (the report says rows are missing);
3. before each reasoning round is added; reasoning stops and the user is told that some inferences are missing.

| Sample | Ontology | Materialized | Inferred | Total | Share of the limit |
|---|---|---|---|---|---|
| Chinook | 634 | 79,151 | 8,727 | 88,512 | 44% |
| Northwind | 800 | 34,513 | 60 | 35,373 | 18% |
| Aero | 550 | 32,275 | 7,636 | 40,461 | 20% |

## Interface

- After step 3, the left panel's Knowledge graph section shows the build stages, the triple counts, the pipeline
  artifacts (`ontology.ttl`, `mapping.ttl`, `shapes.ttl`, `quality-report.ttl`) and the quality panel.
- With a concept selected, the graph can switch to **Instances**: up to 150 individuals of the concept and the
  relationships among them. Inferred relationships are dashed; clicking one opens **Why?**, and every inferred premise
  can be explained in turn.

## API

| Method | Path | |
|---|---|---|
| POST | `/api/sessions/{id}/metrics/check` | `{ grain, expression }` → value, query or reason |
| POST | `/api/sessions/{id}/metrics` | add a metric of the user's own |
| GET | `/api/sessions/{id}/knowledge-graph` | build status, stages, counts, limit |
| GET | `/api/sessions/{id}/quality` | quality panel |
| GET | `/api/sessions/{id}/instances/{classId}` | Instances view |
| GET | `/api/sessions/{id}/inferences/{tripleId}/why` | explanation |
| GET | `/api/sessions/{id}/artifacts/{name}` | Turtle artifact |

Configuration: `KnowledgeGraph:MaxTriples`, `KnowledgeGraph:QueryTimeoutSeconds`, `SqlGuard:TimeoutSeconds`,
`SqlGuard:MaxRows` in `appsettings.json`.
