# Layers: Apache Ossie, NVIDIA Auto Ontology and Wren AI

The ontology you build is the source. From it the app writes models that other tools read, and the
[layers page](https://ontology.omerturkyilmaz.com/layers) shows, element by element, what each one keeps.

| Layer | What it is | File |
|---|---|---|
| SQL schema | The `CREATE TABLE` statements | `*.sql` |
| OWL ontology | What you build in the six steps | `*.ttl` (also RDF/XML, JSON-LD) |
| [Apache Ossie](https://ossie.apache.org/) (incubating) | An open exchange format for semantic models, formerly OSI | `*.ossie.yaml`, version `0.3.0.dev0` |
| [NVIDIA Auto Ontology](https://github.com/NVIDIA/auto-ontology) | Drafts a semantic model from a database; imports and exports Ossie | reads the Ossie file |
| [Wren AI](https://github.com/Canner/WrenAI) | Plans SQL from its own model (MDL) | `*.mdl.json` |

Both files are produced by rules from your decisions. No model is called.

## Getting the files

- **Your own database or a session:** Tools → Export, once step 3 is completed (metrics join in after step 4).
  API: `GET /api/sessions/{id}/export?artifact=ossie` or `artifact=wren`.
- **A sample:** the Download button on the layers page. API: `GET /api/layers/{aero|chinook|northwind}`.

## How elements are written

| In the ontology | Apache Ossie | Wren MDL |
|---|---|---|
| Concept | Dataset named after the label (`Flight Leg` → `flight_leg`); label and other names in `ai_context.synonyms` | Model; label, description and other names in `properties.description` |
| Relationship | Many-to-one relationship, `scheduled_flight_departs_from` | Relationship and a column that leads through it |
| Many-to-many (link table) | The link table as a dataset with two joins; the relationship is a sentence in its `description` | The same |
| Value list | An ordinary dataset | An ordinary model |
| Chain (transitive) | Not expressible; the direct link carries a hint to use a recursive query | The same |
| Class by value | Not expressible | Not expressible |
| Metric | Metric over the grain's fields | Measure in the cube of its grain |
| Metric that reads joined tables | Each joined column is tied to the grain's key, and the join path goes into an `NVIDIA_AUTO_ONTOLOGY` extension | Calculated column that follows the certified joins |

Two details about metrics in Ossie: it evaluates every aggregate on its own dataset, so a plain
`SUM(aircraft_type.SEAT_CAP)` would add up the seats of 10 aircraft types instead of 1,800 legs. Tying the column to the
leg's key makes an engine join from the leg or refuse the metric. And `COUNT(*)` names no dataset, so the grain's key is
counted instead. A metric that uses SQL with no portable form (for example `strftime`) is left out of the Ossie file,
because importers refuse the whole file for one bad metric.

## Loading them

**NVIDIA Auto Ontology.** Settings → Import / Export, or `POST /api/model/import`. Its importer accepts Ossie 0.3.x only
and wants every source as `database.schema.table`; the file uses `{sample or "database"}.main.{table}`, so give your
connection the same database name. Review and certify the elements there.

**Wren AI.** Wren has no SQLite source, so copy the tables into DuckDB first (Python with `duckdb` installed):

```python
import duckdb, sys
source, target = sys.argv[1:3]   # chinook.sqlite chinook.duckdb
con = duckdb.connect(target)
con.execute(f"INSTALL sqlite; LOAD sqlite; ATTACH '{source}' AS src (TYPE sqlite, READ_ONLY)")
for (table,) in con.execute("SELECT table_name FROM duckdb_tables() WHERE database_name = 'src'").fetchall():
    con.execute(f'CREATE TABLE "{table}" AS SELECT * FROM src."{table}"')
```

Name the DuckDB file after the database in the model (`chinook.duckdb`; `database.duckdb` for an upload), because Wren
attaches it under that name. Then point Wren's CLI at the file and the folder:

```bash
echo '{"datasource":"duckdb","url":"/path/to/folder","format":"duckdb"}' > connection.json
wren query --mdl chinook.mdl.json --connection-file connection.json \
  --sql 'SELECT SUM("UnitPrice" * "Quantity") AS revenue FROM invoice_line'
```

Column names keep their case, so quote them. Wren can also import Ossie, but not this file: version 0.18.1 reads the
older 0.1 and 0.2 layouts, takes a 0.3 file without an error and silently drops the renamed parts. Use the MDL file.

## What was checked, and what was not

Checked on 16 and 17 December 2026, on all three samples:

- The Ossie files pass the JSON schema of the specification (`core-spec/ossie-schema.json`, commit `58d5494`).
- The Wren files pass Wren's `mdl.schema.json` (commit `3655bb3`) and load in its engine. All nine certified metrics,
  run by Wren's CLI (0.18.1) on DuckDB copies of the samples, return the values certified in the app.
- The NVIDIA column is derived from the rules of its importer (repository commit `48dd493` and the Ossie converter it
  pins): it reads a dataset's name and description but no `ai_context`, so other names are lost; its joins and foreign
  keys have no name or description, so a relationship arrives as a join without its name or the sentence that says what
  it means; every foreign key is kept but only one join path between the same two tables (the one with the most columns,
  the first in the file on a tie); a metric becomes a saved SQL query, and one over several tables needs `table_refs`. A hand-written Ossie file for Aero with the same constructs passed
  that importer's parser offline.

Not checked: the generated files have not been imported into a running NVIDIA Auto Ontology, and no tool's answers were
compared. The page says what the files can hold, not which tool answers better.

Ossie 0.3 is a draft. When it is released, `OssieModel.Version` has to follow it.

## Where it is in the code

`Domain/Interchange` builds both models and the comparison (`OssieBuilder`, `MdlBuilder`, `LayerComparison`),
`Infrastructure.Semantics/SemanticModelWriter` writes YAML and JSON, `Application/Layers/LayerService` serves the
samples. Snapshot tests pin the files; a test finds every element's line in every file that claims to keep it.

NVIDIA, Wren AI and Apache Ossie are names of their owners. This project is not affiliated with or endorsed by them.
