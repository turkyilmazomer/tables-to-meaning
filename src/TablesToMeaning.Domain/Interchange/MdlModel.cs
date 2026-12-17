namespace TablesToMeaning.Domain.Interchange;

/// <summary>A Wren AI manifest (MDL) as data; a writer turns it into JSON.</summary>
/// <param name="Database">The database the tables are in: Wren attaches a DuckDB file under its file name.</param>
/// <param name="Models">One model per table.</param>
/// <param name="Relationships">Joins between models.</param>
/// <param name="Cubes">Certified metrics, one cube per grain.</param>
/// <param name="LayoutVersion">The wire format version the manifest needs.</param>
public sealed record MdlManifest(string Database, IReadOnlyList<MdlModel> Models, IReadOnlyList<MdlRelationship> Relationships, IReadOnlyList<MdlCube> Cubes, int LayoutVersion);

/// <summary>A model: a table with the columns it exposes.</summary>
/// <param name="Name">Name.</param>
/// <param name="Table">The physical table.</param>
/// <param name="PrimaryKey">Key columns.</param>
/// <param name="Columns">Columns.</param>
/// <param name="Description">Business label, description and other names.</param>
public sealed record MdlModel(string Name, string Table, IReadOnlyList<string> PrimaryKey, IReadOnlyList<MdlColumn> Columns, string? Description);

/// <summary>A column: physical, a relationship handle, or calculated through relationships.</summary>
/// <param name="Name">Name.</param>
/// <param name="Type">SQL type, or the related model for a handle.</param>
/// <param name="NotNull">The column is never null.</param>
/// <param name="Relationship">The relationship behind a handle.</param>
/// <param name="Expression">The expression of a calculated column.</param>
/// <param name="Description">Description, if any.</param>
public sealed record MdlColumn(string Name, string Type, bool NotNull, string? Relationship = null, string? Expression = null, string? Description = null);

/// <summary>A join between two models.</summary>
/// <param name="Name">Name.</param>
/// <param name="From">The many side.</param>
/// <param name="To">The one side.</param>
/// <param name="Condition">Equality condition.</param>
/// <param name="Description">How to read it.</param>
public sealed record MdlRelationship(string Name, string From, string To, string Condition, string Description);

/// <summary>The certified metrics that count the rows of one model.</summary>
/// <param name="Name">Name.</param>
/// <param name="BaseObject">The model.</param>
/// <param name="Measures">Measures.</param>
public sealed record MdlCube(string Name, string BaseObject, IReadOnlyList<MdlMeasure> Measures);

/// <summary>A measure.</summary>
/// <param name="Name">Name.</param>
/// <param name="Expression">Aggregate over the base model's columns.</param>
/// <param name="Type">SQL type.</param>
/// <param name="Description">Description, if any.</param>
public sealed record MdlMeasure(string Name, string Expression, string Type, string? Description);
