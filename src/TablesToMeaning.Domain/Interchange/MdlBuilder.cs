using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Interchange;

/// <summary>
/// Builds the Wren AI manifest (MDL) of an ontology. A metric becomes a measure of the cube on its grain; a column it
/// reads from another table becomes a calculated column of the grain's model, reached through the same many-to-one joins
/// the metric was certified with, so the value stays the same.
/// </summary>
public static class MdlBuilder
{
    private const int StructuredLayout = 2;
    private const int CompositeKeyLayout = 3;
    private const string MeasureType = "DOUBLE";

    /// <summary>Builds the manifest.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (roles, for metric joins).</param>
    /// <param name="ontology">The ontology built from the same state.</param>
    /// <param name="name">The database the tables are in.</param>
    /// <returns>The manifest. A metric whose joins cannot be planned is left out.</returns>
    public static MdlManifest Build(SchemaModel schema, GuidedSessionState state, OntologyModel ontology, string name)
    {
        var context = new Context(schema, state, ontology, new LayerNames(schema, ontology));
        var calculated = new Dictionary<string, List<MdlColumn>>(StringComparer.OrdinalIgnoreCase);
        var cubes = ontology.Metrics
            .GroupBy(metric => context.TableOf(metric.GrainClassId), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Key is not null)
            .Select(group => Cube(context, group.Key!, group, calculated))
            .Where(cube => cube.Measures.Count > 0)
            .ToList();
        var models = schema.Tables
            .OrderBy(table => table.Name, StringComparer.Ordinal)
            .Select(table => Model(context, table, calculated.GetValueOrDefault(table.Name) ?? []))
            .ToList();
        var relationships = schema.ForeignKeys.OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal).Select(context.Relationship).ToList();
        var layout = models.Any(model => model.PrimaryKey.Count > 1) ? CompositeKeyLayout : StructuredLayout;
        return new MdlManifest(LayerNames.Snake(name), models, relationships, cubes, layout);
    }

    private static MdlCube Cube(Context context, string grain, IEnumerable<OntMetric> metrics, Dictionary<string, List<MdlColumn>> calculated)
    {
        var measures = new List<MdlMeasure>();
        var columns = new List<MdlColumn>();
        foreach (var metric in metrics.Where(metric => MetricQueryBuilder.Build(context.Schema, context.State, grain, metric.SqlExpression).Query is not null))
        {
            var expression = MetricExpressionRewriter.Rewrite(metric.SqlExpression, (table, column) => Reference(context, grain, (table, column), columns));
            measures.Add(new MdlMeasure(LayerNames.Of(metric), expression, MeasureType, Text(metric.Label, metric.Description, [])));
        }

        calculated[grain] = columns;
        return new MdlCube(context.Names.Of(grain) + "_metrics", context.Names.Of(grain), measures);
    }

    /// <summary>A column of the grain as it is; a column of another table as a calculated column that follows the certified joins.</summary>
    private static string Reference(Context context, string grain, (string Table, string Column) reference, List<MdlColumn> columns)
    {
        if (string.Equals(reference.Table, grain, StringComparison.OrdinalIgnoreCase))
        {
            return SqlIdentifier.QuoteIfNeeded(reference.Column);
        }

        var target = context.Schema.FindTable(reference.Table)!;
        var source = target.FindColumn(reference.Column)!;
        var name = $"{context.Names.Of(target.Name)}_{LayerNames.Snake(source.Name)}";
        if (columns.All(existing => existing.Name != name))
        {
            var path = JoinPlanner.Plan(context.Schema, context.State, grain, [target.Name]).Joins.Select(context.Names.Handle);
            columns.Add(new MdlColumn(name, SqlType(source), false, Expression: string.Join('.', path.Append(SqlIdentifier.QuoteIfNeeded(source.Name)))));
        }

        return name;
    }

    private static MdlModel Model(Context context, TableInfo table, IReadOnlyList<MdlColumn> calculated)
    {
        var ontClass = context.Ontology.Classes.FirstOrDefault(candidate => string.Equals(candidate.SourceTable, table.Name, StringComparison.OrdinalIgnoreCase));
        var columns = table.Columns.Select(column => new MdlColumn(column.Name, SqlType(column), !column.IsNullable))
            .Concat(context.Schema.ForeignKeys
                .Where(foreignKey => string.Equals(foreignKey.FromTable, table.Name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal)
                .Select(foreignKey => new MdlColumn(context.Names.Handle(foreignKey), context.Names.Of(foreignKey.ToTable), false, context.Names.Of(foreignKey))))
            .Concat(calculated);
        return new MdlModel(
            context.Names.Of(table.Name),
            table.Name,
            [.. table.GetPrimaryKey().Select(column => column.Name)],
            [.. columns],
            ontClass is null ? LayerTexts.Link(table.Name, context.Ontology) : Text(ontClass.Label, ontClass.Description, ontClass.Synonyms ?? []));
    }

    private static string Text(string label, string? description, IReadOnlyList<string> synonyms)
    {
        var text = string.IsNullOrWhiteSpace(description) ? label + "." : $"{label}: {description}";
        return synonyms.Count == 0 ? text : $"{text} Also called: {string.Join(", ", synonyms)}.";
    }

    private static string SqlType(ColumnInfo column) => SqlTypeMapper.ToXsd(column.DeclaredType) switch
    {
        XsdDatatype.XsdInteger => "BIGINT",
        XsdDatatype.XsdDecimal => "DECIMAL",
        XsdDatatype.XsdDouble => "DOUBLE",
        XsdDatatype.XsdBoolean => "BOOLEAN",
        XsdDatatype.XsdDate => "DATE",
        XsdDatatype.XsdDateTime => "TIMESTAMP",
        XsdDatatype.XsdBase64Binary => "BLOB",
        _ => "VARCHAR",
    };

    /// <summary>Shared lookups.</summary>
    private sealed record Context(SchemaModel Schema, GuidedSessionState State, OntologyModel Ontology, LayerNames Names)
    {
        public string? TableOf(string classId) => Ontology.Classes.FirstOrDefault(ontClass => ontClass.Id == classId)?.SourceTable;

        public MdlRelationship Relationship(ForeignKeyInfo foreignKey)
        {
            var (from, to) = (Names.Of(foreignKey.FromTable), Names.Of(foreignKey.ToTable));
            var condition = string.Join(" AND ", foreignKey.FromColumns.Zip(foreignKey.ToColumns, (left, right) =>
                $"{from}.{SqlIdentifier.QuoteIfNeeded(left)} = {to}.{SqlIdentifier.QuoteIfNeeded(right)}"));
            return new MdlRelationship(Names.Of(foreignKey), from, to, condition, LayerTexts.Join(foreignKey, Ontology, Names));
        }
    }
}
