using System.Security.Cryptography;
using System.Text;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Naming;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Querying;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Querying;

/// <summary>An ontology element a question can be linked to.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Kind">Kind.</param>
/// <param name="Label">Label.</param>
/// <param name="ClassIds">Classes the element belongs to (for paths and context).</param>
public sealed record QueryElement(string Id, LinkKind Kind, string Label, IReadOnlyList<string> ClassIds);

/// <summary>
/// Everything a question is answered against: the schema, the ontology built from the user's decisions, the decisions
/// themselves, the values of small lists and the walkthrough's quality notes, on one database.
/// </summary>
/// <param name="Schema">Schema.</param>
/// <param name="Ontology">Ontology.</param>
/// <param name="State">Guided decisions.</param>
/// <param name="Members">Values of enumeration tables, by table.</param>
/// <param name="QualityNotes">Walkthrough notes on quality findings.</param>
/// <param name="DatabasePath">The database.</param>
public sealed record QueryWorld(
    SchemaModel Schema,
    OntologyModel Ontology,
    GuidedSessionState State,
    IReadOnlyDictionary<string, IReadOnlyList<EnumerationMember>> Members,
    IReadOnlyList<QualityNote> QualityNotes,
    string DatabasePath)
{
    private const string MetricPrefix = "metric.";
    private const int HashLength = 16;

    private Dictionary<string, QueryElement>? _elements;
    private List<MacroMetric>? _macroMetrics;

    /// <summary>Gets the elements a question can be linked to, by id.</summary>
    public IReadOnlyDictionary<string, QueryElement> Elements => _elements ??= BuildElements();

    /// <summary>Gets the certified metrics as macros: the step 4 item id, expression and grain.</summary>
    public IReadOnlyList<MacroMetric> MacroMetrics => _macroMetrics ??= [.. State.Decisions
        .Where(decision => decision.Step == GuidedStepKind.DefineMetrics && decision.Value.Metric is not null)
        .Select(decision => new MacroMetric(decision.TargetId, decision.Value.Metric!.Expression, decision.Value.Metric.Grain.Trim()))];

    /// <summary>The ontology id of a metric macro.</summary>
    /// <param name="macroId">The step 4 item id.</param>
    /// <returns>The element id.</returns>
    public static string MetricElementId(string macroId) => MetricPrefix + IriMinter.Sanitize(macroId);

    /// <summary>The element id of a value of a small list.</summary>
    /// <param name="classId">The enumeration's class.</param>
    /// <param name="key">The value's key.</param>
    /// <returns>The element id.</returns>
    public static string ValueElementId(string classId, string key) => classId + "=" + key;

    /// <summary>The macro id of a metric element, or null when the id is not a metric.</summary>
    /// <param name="elementId">The element id.</param>
    /// <returns>The macro id.</returns>
    public string? MacroIdOf(string elementId) => MacroMetrics.FirstOrDefault(metric => MetricElementId(metric.Id) == elementId)?.Id;

    /// <summary>
    /// The tables a certified metric reads: its grain first, then every table its certified joins reach (including
    /// tables between the grain and the expression's tables), then the expression's tables when the joins cannot be planned.
    /// </summary>
    /// <param name="metric">The metric.</param>
    /// <returns>Table names.</returns>
    public IReadOnlyList<string> MetricTables(MacroMetric metric) =>
        [.. Domain.Metrics.MetricQueryBuilder.Build(Schema, State, metric.Grain, metric.Expression).Query?.Tables
            ?? Domain.Metrics.MetricReferences.Tables(metric.Expression).Prepend(metric.Grain)];

    /// <summary>The certified joins of a metric, from its grain to the tables its expression uses (empty when they cannot be planned).</summary>
    /// <param name="metric">The metric.</param>
    /// <returns>Foreign keys in join order.</returns>
    public IReadOnlyList<ForeignKeyInfo> MetricJoins(MacroMetric metric) =>
        Domain.Metrics.JoinPlanner.Plan(Schema, State, metric.Grain, Domain.Metrics.MetricReferences.Tables(metric.Expression)).Joins;

    /// <summary>
    /// Hashes the definition of an element: what decides which SQL is right (a class's label, table and role; an
    /// attribute's column; a relationship's name, ends, source and characteristics; a metric's expression and grain).
    /// Descriptions, synonyms and column labels help linking but do not change the right answer, so they are left out.
    /// Null when the element does not exist.
    /// </summary>
    /// <param name="id">Element id.</param>
    /// <returns>The hash.</returns>
    public string? Fingerprint(string id)
    {
        var text = Definition(id);
        return text is null ? null : Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..HashLength];
    }

    /// <summary>Fingerprints a set of elements.</summary>
    /// <param name="ids">Element ids.</param>
    /// <returns>The fingerprints of the elements that exist, ordered by id.</returns>
    public IReadOnlyList<ElementFingerprint> Fingerprints(IEnumerable<string> ids) =>
        [.. ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(id => (Id: id, Hash: Fingerprint(id))).Where(pair => pair.Hash is not null).Select(pair => new ElementFingerprint(pair.Id, pair.Hash!))];

    /// <summary>Finds a class.</summary>
    /// <param name="id">Class id.</param>
    /// <returns>The class, or null.</returns>
    public OntClass? Class(string id) => Ontology.Classes.FirstOrDefault(ontClass => ontClass.Id == id);

    /// <summary>The class mapped from a table, if any.</summary>
    /// <param name="table">Table name.</param>
    /// <returns>The class, or null.</returns>
    public OntClass? ClassOfTable(string table) =>
        Ontology.Classes.FirstOrDefault(ontClass => string.Equals(ontClass.SourceTable, table, StringComparison.OrdinalIgnoreCase));

    private string? Definition(string id)
    {
        if (Class(id) is { } ontClass)
        {
            return string.Join('|', "class", ontClass.Label, ontClass.SourceTable, ontClass.Role);
        }

        if (Ontology.ObjectProperties.FirstOrDefault(property => property.Id == id) is { } relationship)
        {
            return string.Join('|', "relationship", relationship.Label, relationship.DomainClassId, relationship.RangeClassId, relationship.SourceForeignKeyId,
                relationship.Source, string.Join(',', relationship.Characteristics), relationship.InverseId, string.Join(',', relationship.SuperPropertyIds ?? []));
        }

        if (Ontology.DataProperties.FirstOrDefault(property => property.Id == id) is { } attribute)
        {
            return string.Join('|', "attribute", attribute.SourceTable, attribute.SourceColumn, attribute.Range);
        }

        if (MacroMetrics.FirstOrDefault(metric => MetricElementId(metric.Id) == id) is { } metric)
        {
            return string.Join('|', "metric", metric.Expression, metric.Grain);
        }

        return (Ontology.ValueClasses ?? []).FirstOrDefault(valueClass => valueClass.Id == id) is { } value
            ? string.Join('|', "value-class", value.Label, value.BaseClassId, value.PropertyId, WithinNamespace(value.ValueIri))
            : null;
    }

    /// <summary>
    /// An IRI relative to the ontology's namespace, so fingerprints do not depend on <c>Ontology:BaseIri</c>: the same
    /// definition under another base IRI is the same element.
    /// </summary>
    private string WithinNamespace(string iri) =>
        iri.StartsWith(Ontology.BaseIri, StringComparison.Ordinal) ? iri[Ontology.BaseIri.Length..] : iri;

    private Dictionary<string, QueryElement> BuildElements()
    {
        var elements = new Dictionary<string, QueryElement>(StringComparer.Ordinal);
        foreach (var ontClass in Ontology.Classes)
        {
            elements[ontClass.Id] = new QueryElement(ontClass.Id, LinkKind.Concept, ontClass.Label, [ontClass.Id]);
        }

        foreach (var attribute in Ontology.DataProperties)
        {
            elements[attribute.Id] = new QueryElement(attribute.Id, LinkKind.Attribute, attribute.Label, [attribute.DomainClassId]);
        }

        foreach (var relationship in Ontology.ObjectProperties)
        {
            elements[relationship.Id] = new QueryElement(relationship.Id, LinkKind.Relationship, relationship.Label, [relationship.DomainClassId, relationship.RangeClassId]);
        }

        foreach (var valueClass in Ontology.ValueClasses ?? [])
        {
            elements[valueClass.Id] = new QueryElement(valueClass.Id, LinkKind.ValueClass, valueClass.Label, [valueClass.BaseClassId]);
        }

        foreach (var (table, members) in Members)
        {
            if (ClassOfTable(table) is not { } enumeration)
            {
                continue;
            }

            foreach (var member in members)
            {
                var id = ValueElementId(enumeration.Id, member.Key);
                elements[id] = new QueryElement(id, LinkKind.Value, member.Label, [enumeration.Id]);
            }
        }

        foreach (var metric in Ontology.Metrics)
        {
            var macro = MacroMetrics.FirstOrDefault(candidate => MetricElementId(candidate.Id) == metric.Id);
            var classes = macro is null
                ? [metric.GrainClassId]
                : MetricTables(macro).Select(ClassOfTable).OfType<OntClass>().Select(ontClass => ontClass.Id).Distinct().ToList();
            elements[metric.Id] = new QueryElement(metric.Id, LinkKind.Metric, metric.Label, classes);
        }

        return elements;
    }
}
