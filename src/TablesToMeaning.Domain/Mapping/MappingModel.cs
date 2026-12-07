using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Mapping;

/// <summary>
/// The R2RML mapping as a model: the R2RML Turtle is written from it, and the materializer executes it, so both always
/// agree.
/// </summary>
/// <param name="BaseIri">The ontology namespace.</param>
/// <param name="DataNamespace">The namespace of individuals.</param>
/// <param name="TriplesMaps">One triples map per concept or enumeration table, per link table and per reverse relationship.</param>
public sealed record MappingModel(string BaseIri, string DataNamespace, IReadOnlyList<TriplesMap> TriplesMaps)
{
    /// <summary>Gets the namespace of the triples maps (<c>{ontology}mapping#</c>).</summary>
    public string MappingNamespace => BaseIri.TrimEnd('#', '/') + "/mapping#";
}

/// <summary>A triples map: a logical table and how each row becomes triples.</summary>
/// <param name="Id">Local name in the mapping namespace.</param>
/// <param name="Table">The source table.</param>
/// <param name="Sql">The query the materializer runs (the R2RML view when <paramref name="IsView"/>).</param>
/// <param name="IsView">The logical table is an R2RML view (<c>rr:sqlQuery</c>) because values are normalized; otherwise <c>rr:tableName</c>.</param>
/// <param name="Subject">The subject IRI template.</param>
/// <param name="ClassIri">The class every subject gets (null for link tables and reverse relationships).</param>
/// <param name="PredicateObjects">Predicate-object maps.</param>
public sealed record TriplesMap(
    string Id,
    string Table,
    string Sql,
    bool IsView,
    IriTemplate Subject,
    string? ClassIri,
    IReadOnlyList<PredicateObjectMap> PredicateObjects);

/// <summary>An IRI template <c>{data}{ClassId}/{col}[;{col}]</c>.</summary>
/// <param name="ClassId">The class local name in the IRI.</param>
/// <param name="Columns">Columns (of the logical table) whose values form the key, in key order.</param>
public sealed record IriTemplate(string ClassId, IReadOnlyList<string> Columns)
{
    /// <summary>Writes the R2RML template string.</summary>
    /// <param name="dataNamespace">The data namespace.</param>
    /// <returns>The template, for example <c>…/data/Employee/{"EmployeeId"}</c>.</returns>
    public string ToR2rml(string dataNamespace) =>
        $"{dataNamespace}{ClassId}/{string.Join(DataIris.KeySeparator, Columns.Select(column => "{\"" + column.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"}"))}";
}

/// <summary>Kinds of object maps.</summary>
public enum ObjectMapKind
{
    /// <summary>A literal from a column.</summary>
    Column,

    /// <summary>An IRI from a template.</summary>
    Template,

    /// <summary>A constant IRI.</summary>
    Constant,
}

/// <summary>A predicate with its object map.</summary>
/// <param name="PredicateIri">The predicate.</param>
/// <param name="Kind">Object map kind.</param>
/// <param name="Column">The column (column maps).</param>
/// <param name="Datatype">The literal datatype (column maps).</param>
/// <param name="Template">The IRI template (template maps).</param>
/// <param name="Constant">The constant IRI (constant maps).</param>
public sealed record PredicateObjectMap(
    string PredicateIri,
    ObjectMapKind Kind,
    string? Column = null,
    XsdDatatype? Datatype = null,
    IriTemplate? Template = null,
    string? Constant = null);
