# Northwind sample

| | |
|---|---|
| Source | [jpwhite3/northwind-SQLite3](https://github.com/jpwhite3/northwind-SQLite3), commit `4f56e7f5906dfd23b25244c5bfe8fb5da6402efd`, file `src/create.sql` |
| License | MIT, Copyright (c) 2016 JP White — see [source/LICENSE](source/LICENSE) |
| Vendored script | [source/create.sql](source/create.sql), SHA-256 in [source/create.sql.sha256](source/create.sql.sha256) |
| Database | [db.sqlite](db.sqlite), SHA-256 in [db.sqlite.sha256](db.sqlite.sha256) |

## Origin note

The upstream README describes this database as "a version of the Microsoft Access 2000 Northwind sample database, re-engineered for SQLite3". The licensing terms of the original Access sample were never published explicitly. The same Northwind data is published by Microsoft under the MIT license in [microsoft/sql-server-samples](https://github.com/microsoft/sql-server-samples/tree/master/samples/databases/northwind-pubs) (`instnwnd.sql`), and the SQLite port itself is MIT-licensed by its author. We use the port under its MIT license and keep this note for transparency.

## What we use

Only `src/create.sql` (original data size: 830 orders, 2,155 order lines). The upstream prebuilt `dist/northwind.db` (24.7 MB) is **not** used: its population script inflates the order data and the file exceeds the 20 MB ingest limit.

## Rebuilding

```bash
dotnet run --project tools/TablesToMeaning.SampleBuilder -- build-northwind
```

The builder verifies the pinned checksum of `create.sql` before executing it, splits it into statements with SQLite's `sqlite3_complete`, loads it with foreign-key enforcement off (the script's own `PRAGMA foreign_keys=off` has no effect inside a transaction), asserts the expected table and row counts, runs `VACUUM`, and verifies the output checksum. The build is byte-for-byte reproducible.

## Fit with plan limits

| Check | Value | Limit |
|---|---|---|
| File size | 561,152 bytes (0.54 MB) | 20 MB |
| Tables | 13 (16 views are ignored) | 100 |
| Rows | 3,310 | — |
| Estimated materialized triples (direct mapping: 1 `rdf:type` per row + 1 per non-null cell + 1 per non-null FK value) | 34,718 | 200,000 |

The pipeline reads tables only; the views from the upstream script are present in the file but ignored.
