# The `ttm:` vocabulary

Namespace: `https://ontology.omerturkyilmaz.com/vocab#` (prefix `ttm`). `https://ontology.omerturkyilmaz.com/vocab`
redirects to this page.

The exports use standard vocabularies wherever one exists: OWL for classes and properties, RDFS for labels and
domains, SKOS for value lists, R2RML for the mapping and SHACL for the shapes. `ttm:` holds only what none of them
covers: where an element came from in the database, who decided it, certified metrics, and the bookkeeping of the
quality report. Exporting without provenance (an option in Export) leaves out the provenance and source annotations.

The IRIs of the generated ontologies (for example `https://ontology.omerturkyilmaz.com/chinook/Album`) are
identifiers, not web pages: the server answers them with 404. Choose your own base IRI in Export if you publish an
ontology.

## Source mapping (annotation properties)

| Term | On | Meaning |
|---|---|---|
| `ttm:sourceTable` | classes, value lists, properties | The table the element comes from. |
| `ttm:sourceColumn` | data properties | The column the property comes from. |
| `ttm:sourceForeignKey` | object properties | The foreign key, as `Table.Column->Table.Column`. |
| `ttm:domainScheme` | data properties of a value list | The value list (SKOS concept scheme) whose concepts the property describes; `rdfs:domain` is `skos:Concept`. |
| `ttm:rangeScheme` | object properties to a value list | The value list whose concepts the property points to; `rdfs:range` is `skos:Concept`. The SHACL shapes check it with `skos:inScheme`. |

## Provenance (annotation properties)

| Term | Meaning |
|---|---|
| `ttm:provenance` | Who decided the element, one of the values below. |
| `ttm:confidence` | The confidence a language model reported for its own suggestion (0–1). It is not a measured accuracy. |

| Value | Meaning |
|---|---|
| `ttm:DirectMapping` | Derived mechanically from the declared schema. |
| `ttm:Inferred` | Found by a deterministic rule, for example a foreign key that was never declared. |
| `ttm:LlmSuggested` | Suggested by a language model. |
| `ttm:UserAccepted` | Accepted by the user as suggested. |
| `ttm:UserEdited` | Changed by the user. |
| `ttm:Suggested` | Proposed by a rule and applied without review (the user skipped the item). |

## Metrics

A certified metric is an individual of `ttm:Metric`.

| Term | Meaning |
|---|---|
| `ttm:Metric` | Class: a business number with one certified definition. |
| `ttm:expression` | The aggregate SQL expression, for example `SUM(InvoiceLine.UnitPrice * InvoiceLine.Quantity)`. |
| `ttm:grain` | The class whose rows the metric counts once each. |
| `ttm:format` | How the value is shown: `Number`, `Currency`, `Percent` or `Minutes`. |
| `ttm:value` | The value on the data when it was certified. |
| `ttm:usesProperty` | A property the expression reads. |

## Quality report (SHACL)

| Term | Meaning |
|---|---|
| `ttm:constraintId` | The id of a property shape; the quality report traces each finding back to it. |
| `ttm:constraintSource` | Where the constraint comes from: `NotNull`, `DeclaredType`, `ForeignKey`, `Functional`, `Unique` (from the schema) or `ProfileUsuallyFilled`, `ProfilePattern`, `ProfileNonNegative` (from the data). |
| `ttm:inferredFromData` | `true` when the constraint was inferred from the data (for example a column filled in at least 95% of rows): a missing value may have a real meaning. |
