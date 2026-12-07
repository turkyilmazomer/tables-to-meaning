# Chinook sample

| | |
|---|---|
| Source | [lerocha/chinook-database](https://github.com/lerocha/chinook-database), release [v1.4.5](https://github.com/lerocha/chinook-database/releases/tag/v1.4.5) (tag commit `4a944a942426e1f3263fe539155fb7ef92b04b4a`), asset `Chinook_Sqlite.sqlite` |
| License | MIT, Copyright (c) 2008-2024 Luis Rocha — see [LICENSE.md](LICENSE.md) |
| Database | [db.sqlite](db.sqlite) (unmodified release asset), SHA-256 in [db.sqlite.sha256](db.sqlite.sha256) |

## Re-fetching

```bash
dotnet run --project tools/TablesToMeaning.SampleBuilder -- fetch-chinook
```

The command downloads the pinned asset and fails unless its SHA-256 matches the committed checksum.

## Fit with plan limits

| Check | Value | Limit |
|---|---|---|
| File size | 1,067,008 bytes (1.02 MB) | 20 MB |
| Tables | 11 | 100 |
| Rows | 15,607 | — |
| Estimated materialized triples (direct mapping: 1 `rdf:type` per row + 1 per non-null cell + 1 per non-null FK value) | 113,951 | 200,000 |
