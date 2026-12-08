namespace TablesToMeaning.Domain.Shapes;

/// <summary>SHACL severities.</summary>
public enum ShapeSeverity
{
    /// <summary>The data breaks a declared rule.</summary>
    Violation,

    /// <summary>The data breaks a rule inferred from the data.</summary>
    Warning,

    /// <summary>Informational.</summary>
    Info,
}

/// <summary>Where a constraint comes from; shown in the quality panel.</summary>
public enum ConstraintSource
{
    /// <summary>The column is declared NOT NULL.</summary>
    NotNull,

    /// <summary>The column's declared type.</summary>
    DeclaredType,

    /// <summary>A foreign key or relationship: the object must be of the target class.</summary>
    ForeignKey,

    /// <summary>The relationship was marked functional in step 3.</summary>
    Functional,

    /// <summary>A UNIQUE index on a column that is not the key.</summary>
    Unique,

    /// <summary>Inferred from the data: the column is filled in at least 95% of rows.</summary>
    ProfileUsuallyFilled,

    /// <summary>Inferred from the data: at least 95% of values follow a pattern.</summary>
    ProfilePattern,

    /// <summary>Inferred from the data: no value is negative.</summary>
    ProfileNonNegative,
}

/// <summary>The SHACL shapes as a model (written as Turtle; findings are traced back to constraints by id).</summary>
/// <param name="Namespace">The shapes namespace (<c>{ontology}shapes#</c>).</param>
/// <param name="NodeShapes">One node shape per class.</param>
public sealed record ShapeModel(string Namespace, IReadOnlyList<NodeShape> NodeShapes)
{
    /// <summary>Finds a constraint by id.</summary>
    /// <param name="id">The constraint id.</param>
    /// <returns>The constraint and its node shape, or nulls.</returns>
    public (NodeShape? Shape, PropertyConstraint? Constraint) Find(string id)
    {
        foreach (var shape in NodeShapes)
        {
            if (shape.Constraints.FirstOrDefault(constraint => constraint.Id == id) is { } constraint)
            {
                return (shape, constraint);
            }
        }

        return (null, null);
    }
}

/// <summary>A node shape targeting a class.</summary>
/// <param name="Id">Local name.</param>
/// <param name="ClassId">The class local name.</param>
/// <param name="TargetClassIri"><c>sh:targetClass</c> for concepts; null for enumerations.</param>
/// <param name="TargetSubjectsOfIri">
/// <c>sh:targetSubjectsOf</c> for enumerations: their members are all <c>skos:Concept</c>, so they are targeted through
/// the key property only members of this scheme have.
/// </param>
/// <param name="SourceTable">The table behind the class.</param>
/// <param name="Constraints">One property shape per constraint and source.</param>
public sealed record NodeShape(
    string Id,
    string ClassId,
    string? TargetClassIri,
    string? TargetSubjectsOfIri,
    string SourceTable,
    IReadOnlyList<PropertyConstraint> Constraints);

/// <summary>One constraint on a property (one SHACL property shape).</summary>
/// <param name="Id">Identifier (local name in the shapes namespace).</param>
/// <param name="PathIri">The property.</param>
/// <param name="SourceColumn">The column, for data properties and foreign keys.</param>
/// <param name="Source">Where the constraint comes from.</param>
/// <param name="Severity">Severity of a finding.</param>
/// <param name="MinCount"><c>sh:minCount</c>.</param>
/// <param name="MaxCount"><c>sh:maxCount</c>.</param>
/// <param name="DatatypeIri"><c>sh:datatype</c>.</param>
/// <param name="ClassIri"><c>sh:class</c>.</param>
/// <param name="Pattern"><c>sh:pattern</c>.</param>
/// <param name="MinInclusive"><c>sh:minInclusive</c>.</param>
/// <param name="FilledShare">Share of rows with a value (usually-filled constraints).</param>
/// <param name="SchemeIri">For a value list: the SKOS concept scheme the value must be in (<c>skos:inScheme</c>).</param>
public sealed record PropertyConstraint(
    string Id,
    string PathIri,
    string? SourceColumn,
    ConstraintSource Source,
    ShapeSeverity Severity,
    int? MinCount = null,
    int? MaxCount = null,
    string? DatatypeIri = null,
    string? ClassIri = null,
    string? Pattern = null,
    decimal? MinInclusive = null,
    double? FilledShare = null,
    string? SchemeIri = null)
{
    /// <summary>Gets a value indicating whether the constraint was inferred from the data rather than declared.</summary>
    public bool InferredFromData => Source is ConstraintSource.ProfileUsuallyFilled or ConstraintSource.ProfilePattern or ConstraintSource.ProfileNonNegative;
}
