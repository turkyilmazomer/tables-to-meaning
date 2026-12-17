using System.Collections.Frozen;
using System.Text.RegularExpressions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Interchange;

/// <summary>
/// Builds the Apache Ossie model of an ontology. Link tables are datasets again (Ossie has no many-to-many
/// relationship) and every join is written from the many side. Ossie evaluates each aggregate on its own dataset, so a
/// column a metric reads from a joined table is tied to the grain's key: an engine joins from the grain and is right, or
/// refuses the metric, but never adds up the wrong rows.
/// </summary>
public static partial class OssieBuilder
{
    private const string SqliteSchema = "main";
    private const int RegexTimeoutMilliseconds = 100;

    /// <summary>Functions a certified expression may call that mean the same in Ossie's portable SQL.</summary>
    private static readonly FrozenSet<string> PortableFunctions =
        new[] { "sum", "count", "avg", "min", "max", "round", "abs", "coalesce", "nullif", "lower", "upper", "length", "trim" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Builds the model.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="profiles">Column profiles (dates stored as text).</param>
    /// <param name="state">The guided state (roles, for metric joins).</param>
    /// <param name="ontology">The ontology built from the same state.</param>
    /// <param name="name">The model's name, also the database part of every source.</param>
    /// <returns>The model. A metric without a portable form is left out: one bad metric makes importers refuse the file.</returns>
    public static OssieModel Build(SchemaModel schema, IReadOnlyList<TableProfile> profiles, GuidedSessionState state, OntologyModel ontology, string name)
    {
        var context = new Context(schema, state, ontology, new LayerNames(schema, ontology));
        return new OssieModel(
            LayerNames.Snake(name),
            $"Semantic model of {name}, exported from Tables to Meaning.",
            [.. schema.Tables.OrderBy(table => table.Name, StringComparer.Ordinal).Select(table => Dataset(table, profiles, context, name))],
            [.. schema.ForeignKeys.OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal).Select(foreignKey => Relationship(foreignKey, context))],
            [.. ontology.Metrics.Select(metric => Metric(metric, context)).OfType<OssieMetric>()]);
    }

    private static OssieDataset Dataset(TableInfo table, IReadOnlyList<TableProfile> profiles, Context context, string database)
    {
        var ontClass = context.Ontology.Classes.FirstOrDefault(candidate => Same(candidate.SourceTable, table.Name));
        var profile = profiles.FirstOrDefault(candidate => Same(candidate.Table, table.Name));
        return new OssieDataset(
            context.Names.Of(table.Name),
            string.Join('.', new[] { LayerNames.Snake(database), SqliteSchema, table.Name }.Select(SqlIdentifier.QuoteIfNeeded)),
            [.. table.GetPrimaryKey().Select(column => column.Name)],
            // A link table's relationship goes into the description: importers that read nothing else still keep it.
            ontClass is null ? LayerTexts.Link(table.Name, context.Ontology) : ontClass.Description,
            ontClass is null ? [] : [.. (ontClass.Synonyms ?? []).Prepend(ontClass.Label).Distinct(StringComparer.OrdinalIgnoreCase)],
            [.. table.Columns.Select(column => Field(column, profile, Label(context.Ontology, table.Name, column.Name)))]);
    }

    private static string? Label(OntologyModel ontology, string table, string column) =>
        ontology.DataProperties.FirstOrDefault(property => Same(property.SourceTable, table) && Same(property.SourceColumn, column))?.Label;

    private static OssieField Field(ColumnInfo column, TableProfile? profile, string? label)
    {
        var range = SqlTypeMapper.ToXsd(column.DeclaredType);
        var holdsDates = profile?.Columns.FirstOrDefault(candidate => Same(candidate.Column, column.Name))?.Pattern == ValuePattern.Date;
        return new OssieField(
            column.Name,
            SqlIdentifier.QuoteIfNeeded(column.Name),
            label is null || Same(label, column.Name) ? null : label,
            Datatype(range),
            holdsDates && range == XsdDatatype.XsdString);
    }

    private static string Datatype(XsdDatatype range) => range switch
    {
        XsdDatatype.XsdInteger => "Integer",
        XsdDatatype.XsdDecimal => "Decimal",
        XsdDatatype.XsdDouble => "Float",
        XsdDatatype.XsdBoolean => "Boolean",
        XsdDatatype.XsdDate => "Date",
        XsdDatatype.XsdDateTime => "DateTime",
        XsdDatatype.XsdBase64Binary => "Opaque",
        _ => "String",
    };

    private static OssieRelationship Relationship(ForeignKeyInfo foreignKey, Context context) => new(
        context.Names.Of(foreignKey),
        context.Names.Of(foreignKey.FromTable),
        context.Names.Of(foreignKey.ToTable),
        foreignKey.FromColumns,
        foreignKey.ToColumns,
        LayerTexts.Join(foreignKey, context.Ontology, context.Names));

    private static OssieMetric? Metric(OntMetric metric, Context context)
    {
        var grain = context.Ontology.Classes.FirstOrDefault(ontClass => ontClass.Id == metric.GrainClassId)?.SourceTable;
        if (grain is null || !IsPortable(metric.SqlExpression) || MetricQueryBuilder.Build(context.Schema, context.State, grain, metric.SqlExpression).Query is not { } query)
        {
            return null;
        }

        IReadOnlyList<string> path = query.Columns.Any(column => !Same(column.Table, grain)) ? [.. query.Tables.Select(context.Names.Of)] : [];
        var description = metric.Description.Length == 0 ? null : metric.Description;
        return new OssieMetric(LayerNames.Of(metric), metric.Label, description, Portable(metric.SqlExpression, context, grain), path, context.Names.Of(grain), metric.Format);
    }

    /// <summary>Qualifies the references with their datasets; counts the grain's key instead of <c>*</c>, which names no dataset.</summary>
    private static string Portable(string expression, Context context, string grain)
    {
        var dataset = context.Names.Of(grain);
        var key = context.Schema.FindTable(grain)!.GetPrimaryKey() is [var first, ..] ? $"{dataset}.{SqlIdentifier.QuoteIfNeeded(first.Name)}" : null;
        var qualified = MetricExpressionRewriter.Rewrite(expression, (table, column) =>
        {
            var reference = $"{context.Names.Of(table)}.{SqlIdentifier.QuoteIfNeeded(column)}";
            return key is null || Same(table, grain) ? reference : $"CASE WHEN {key} IS NOT NULL THEN {reference} END";
        });
        return key is null ? qualified : CountRowsRegex().Replace(qualified, _ => $"COUNT({key})");
    }

    private static bool IsPortable(string expression)
    {
        var (tokens, error) = MetricExpressionLexer.Tokenize(expression);
        return error is null && tokens.Zip(tokens.Skip(1)).All(pair =>
            pair.First.Kind != MetricTokenKind.Identifier
            || pair.Second is not { Kind: MetricTokenKind.Symbol, Value: "(" }
            || SqlIdentifier.Keywords.Contains(pair.First.Value)
            || PortableFunctions.Contains(pair.First.Value));
    }

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\bCOUNT\(\s*\*\s*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeoutMilliseconds)]
    private static partial Regex CountRowsRegex();

    private sealed record Context(SchemaModel Schema, GuidedSessionState State, OntologyModel Ontology, LayerNames Names);
}
