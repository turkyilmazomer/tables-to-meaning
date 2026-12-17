using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Interchange;

/// <summary>
/// Follows every element of an ontology through the layers: what the raw schema already says, what the ontology adds, and
/// what is left in the files other tools read. Computed from the model and the files built from it, never from a list of
/// claims. The NVIDIA column applies the rules of its Ossie importer (docs/layers.md names them and the commit read).
/// </summary>
public static class LayerComparison
{
    /// <summary>Compares the layers.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="ontology">The ontology.</param>
    /// <param name="ossie">The Ossie model built from it.</param>
    /// <param name="manifest">The Wren manifest built from it.</param>
    /// <returns>The elements: concepts and value lists, relationships, classes by value, metrics.</returns>
    public static IReadOnlyList<LayerElement> Build(SchemaModel schema, OntologyModel ontology, OssieModel ossie, MdlManifest manifest)
    {
        var context = new Context(schema, ontology, ossie, manifest, new LayerNames(schema, ontology));
        return
        [
            .. ontology.Classes.Select(ontClass => Concept(ontClass, context)),
            .. ontology.ObjectProperties.Select(property => Relationship(property, context)).OfType<LayerElement>(),
            .. (ontology.ValueClasses ?? []).Select(ValueClass),
            .. ontology.Metrics.Select(metric => Metric(metric, context)),
        ];
    }

    private static LayerElement Concept(OntClass ontClass, Context context)
    {
        var name = context.Names.Of(ontClass.SourceTable);
        var isList = ontClass.Role == TableRole.Enumeration;
        var table = CreateTable(ontClass.SourceTable);
        var schemaCell = IsReadableName(ontClass.SourceTable, ontClass.Label)
            ? new LayerCell(LayerSupport.Partial, "tableOnly", table)
            : new LayerCell(LayerSupport.Partial, "codeName", table);
        var layers = isList
            ? Cells(schemaCell, "valueList", ontClass.Id, List(OssieName(name)), List(OssieName(name)), List(WrenName(name)))
            : Cells(schemaCell, "concept", ontClass.Id, Kept(Named(ontClass), OssieName(name)), Imported(ontClass, name), Kept(Named(ontClass), WrenName(name)));
        return new LayerElement(ontClass.Id, isList ? LayerElementKind.ValueList : LayerElementKind.Concept, ontClass.Label, ontClass.SourceTable, layers);

        static LayerCell List(string anchor) => new(LayerSupport.Partial, "listAsTable", anchor);
    }

    /// <summary>NVIDIA's importer reads a dataset's name and description, not its synonyms.</summary>
    private static LayerCell Imported(OntClass ontClass, string name) => HasSynonyms(ontClass)
        ? new LayerCell(LayerSupport.Partial, "synonymsDropped", OssieName(name))
        : Kept(Named(ontClass), OssieName(name));

    private static string Named(OntClass ontClass) => HasSynonyms(ontClass) ? "named" : "nameOnly";

    private static bool HasSynonyms(OntClass ontClass) => ontClass.Synonyms is { Count: > 0 };

    /// <summary>Whether the table's own name already reads as the label: <c>Customers</c> or <c>InvoiceLine</c> for
    /// <c>Customer</c> and <c>Invoice Line</c>, but not <c>FLT_LEG</c> for <c>Flight Leg</c>.</summary>
    private static bool IsReadableName(string table, string label) => Singular(Letters(table)) == Singular(Letters(label));

    private static string Letters(string name) => new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    private static string Singular(string word)
    {
        const string Ies = "ies";
        if (word.EndsWith(Ies, StringComparison.Ordinal))
        {
            return string.Concat(word.AsSpan(0, word.Length - Ies.Length), "y");
        }

        return word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;
    }

    private static LayerElement? Relationship(OntObjectProperty property, Context context)
    {
        if (property.Source == ObjectPropertySource.LinkTable)
        {
            var name = context.Names.Of(property.SourceForeignKeyId);
            static LayerCell Joins(string anchor) => new(LayerSupport.Partial, "twoJoins", anchor);
            return new LayerElement(property.Id, LayerElementKind.ManyToMany, property.Label, property.SourceForeignKeyId,
                Cells(new LayerCell(LayerSupport.Partial, "linkTable", CreateTable(property.SourceForeignKeyId)), "manyToMany", property.Id, Joins(OssieName(name)), Joins(OssieName(name)), Joins(WrenName(name))));
        }

        if (context.Schema.ForeignKeys.FirstOrDefault(candidate => candidate.Id == property.SourceForeignKeyId) is not { } foreignKey)
        {
            return null;
        }

        if (property.Source == ObjectPropertySource.Chain)
        {
            return new LayerElement(property.Id, LayerElementKind.Chain, property.Label, foreignKey.Id, Cells(Lost("noChain"), "chain", property.Id, Lost("noChain"), Lost("noChain"), Lost("noChain")));
        }

        var join = context.Names.Of(foreignKey);
        var schemaCell = foreignKey.IsInferred ? Lost("undeclared") : new LayerCell(LayerSupport.Partial, "declaredKey", CreateTable(foreignKey.FromTable));
        // NVIDIA's joins and foreign keys have no name or description: the join arrives, what it means does not.
        var nvidia = new LayerCell(LayerSupport.Partial, IsKeptJoin(foreignKey, context.Schema) ? "unnamedJoin" : "secondJoin", OssieName(join));
        return new LayerElement(property.Id, LayerElementKind.Relationship, property.Label, foreignKey.Id,
            Cells(schemaCell, "relationship", property.Id, Kept("join", OssieName(join)), nvidia, Kept("join", WrenName(join))));
    }

    /// <summary>
    /// NVIDIA's importer keeps every foreign key but one join path between the same two tables: the one with the most
    /// columns, the first in the file on a tie. The Ossie file lists relationships in foreign key id order.
    /// </summary>
    private static bool IsKeptJoin(ForeignKeyInfo foreignKey, SchemaModel schema) =>
        schema.ForeignKeys
            .Where(other => Same(other.FromTable, foreignKey.FromTable) && Same(other.ToTable, foreignKey.ToTable))
            .OrderByDescending(other => other.FromColumns.Count)
            .ThenBy(other => other.Id, StringComparer.Ordinal)
            .First().Id == foreignKey.Id;

    private static LayerElement ValueClass(OntValueClass valueClass) => new(valueClass.Id, LayerElementKind.ValueClass, valueClass.Label, valueClass.PropertyId,
        Cells(Lost("noValueClass"), "valueClass", valueClass.Id, Lost("noValueClass"), Lost("noValueClass"), Lost("noValueClass")));

    private static LayerElement Metric(OntMetric metric, Context context)
    {
        var name = LayerNames.Of(metric);
        var exported = context.Ossie.Metrics.FirstOrDefault(candidate => candidate.Name == name);
        var ossie = exported switch
        {
            null => Lost("notPortable"),
            { JoinPath.Count: > 0 } => new LayerCell(LayerSupport.Partial, "metricAcrossTables", OssieName(name)),
            _ => Kept("metric", OssieName(name)),
        };
        var nvidia = exported is null ? Lost("notPortable") : Kept("metricImported", OssieName(name));
        var wren = context.Manifest.Cubes.Any(cube => cube.Measures.Any(measure => measure.Name == name)) ? Kept("measure", WrenName(name)) : Lost("notPortable");
        var layers = Cells(Lost("noMetric"), "metricStored", metric.Id, ossie, nvidia, wren);

        // OWL has no arithmetic: the definition is stored as an annotation that standard OWL tools show but cannot run.
        var withOwl = new Dictionary<LayerKind, LayerCell>(layers) { [LayerKind.Owl] = layers[LayerKind.Owl] with { Support = LayerSupport.Partial } };
        return new LayerElement(metric.Id, LayerElementKind.Metric, metric.Label, metric.GrainClassId, withOwl);
    }

    private static Dictionary<LayerKind, LayerCell> Cells(LayerCell schema, string owlReason, string owlId, LayerCell ossie, LayerCell nvidia, LayerCell wren) => new()
    {
        [LayerKind.Schema] = schema,
        [LayerKind.Owl] = Kept(owlReason, $":{owlId} a"),
        [LayerKind.Ossie] = ossie,
        [LayerKind.Nvidia] = nvidia,
        [LayerKind.Wren] = wren,
    };

    private static LayerCell Kept(string reason, string anchor) => new(LayerSupport.Kept, reason, anchor);

    private static LayerCell Lost(string reason) => new(LayerSupport.Lost, reason, null);

    private static string CreateTable(string table) => $"CREATE TABLE {SqlIdentifier.QuoteIfNeeded(table)} (";

    private static string OssieName(string name) => $"- name: {name}";

    private static string WrenName(string name) => $"\"name\": \"{name}\"";

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private sealed record Context(SchemaModel Schema, OntologyModel Ontology, OssieModel Ossie, MdlManifest Manifest, LayerNames Names);
}
