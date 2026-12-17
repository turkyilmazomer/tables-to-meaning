using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Domain.Interchange;

/// <summary>An Apache Ossie semantic model (core specification), as data; a writer turns it into YAML.</summary>
/// <param name="Name">Model name.</param>
/// <param name="Description">Description.</param>
/// <param name="Datasets">One dataset per table.</param>
/// <param name="Relationships">Equality joins, always from the many side.</param>
/// <param name="Metrics">Model-scoped metrics.</param>
public sealed record OssieModel(
    string Name,
    string Description,
    IReadOnlyList<OssieDataset> Datasets,
    IReadOnlyList<OssieRelationship> Relationships,
    IReadOnlyList<OssieMetric> Metrics)
{
    /// <summary>The specification version the model follows: a draft, the only one NVIDIA Auto Ontology's importer reads (0.3.x).</summary>
    public const string Version = "0.3.0.dev0";
}

/// <summary>A dataset: a table with the fields other layers may use.</summary>
/// <param name="Name">Name.</param>
/// <param name="Source">The table as <c>database.schema.table</c>, parts quoted when needed.</param>
/// <param name="PrimaryKey">Field names of the primary key (empty when the table has none).</param>
/// <param name="Description">Description, if any.</param>
/// <param name="Synonyms">The business label and the other names.</param>
/// <param name="Instructions">How a link table reads, for AI tools.</param>
/// <param name="Fields">Fields.</param>
public sealed record OssieDataset(
    string Name,
    string Source,
    IReadOnlyList<string> PrimaryKey,
    string? Description,
    IReadOnlyList<string> Synonyms,
    string? Instructions,
    IReadOnlyList<OssieField> Fields);

/// <summary>A field: one column.</summary>
/// <param name="Name">Name.</param>
/// <param name="Expression">The source column, quoted when needed.</param>
/// <param name="DisplayName">A readable label, when it differs from the column.</param>
/// <param name="Datatype">Ossie datatype.</param>
/// <param name="IsTime">Marks a date the datatype does not show (a text column holding dates).</param>
public sealed record OssieField(string Name, string Expression, string? DisplayName, string Datatype, bool IsTime);

/// <summary>A relationship between two datasets, from the side with the foreign key.</summary>
/// <param name="Name">Name.</param>
/// <param name="From">The referencing dataset.</param>
/// <param name="To">The referenced dataset.</param>
/// <param name="FromColumns">Referencing fields.</param>
/// <param name="ToColumns">Referenced fields.</param>
/// <param name="Instructions">How to read it, for AI tools.</param>
public sealed record OssieRelationship(string Name, string From, string To, IReadOnlyList<string> FromColumns, IReadOnlyList<string> ToColumns, string Instructions);

/// <summary>A metric.</summary>
/// <param name="Name">Name.</param>
/// <param name="DisplayName">Label.</param>
/// <param name="Description">Description, if any.</param>
/// <param name="Sql">The portable expression over dataset fields.</param>
/// <param name="JoinPath">The datasets the certified joins go through, grain first; empty when the grain is enough.</param>
/// <param name="Grain">The dataset whose rows are counted once.</param>
/// <param name="Format">Display format.</param>
public sealed record OssieMetric(string Name, string DisplayName, string? Description, string Sql, IReadOnlyList<string> JoinPath, string Grain, MetricFormat Format);
