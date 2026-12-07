using System.Collections.Frozen;
using System.Globalization;
using TablesToMeaning.Domain.Metrics;
using TablesToMeaning.Domain.Naming;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Guided.Rules;

/// <summary>
/// Step 4 rules. On the first concept table with a price-like and a quantity-like column: MT1 revenue (price × quantity,
/// times 1 − discount when a discount column exists), MT2 units sold, MT3 average order value (revenue per distinct
/// parent row, when the table's name starts with the singular name of a table it references). On a column whose name
/// says delay and minutes: MT5 on-time rate (share of rows below <see cref="OnTimeThresholdMinutes"/>) and MT6 average
/// delay. MT4 utilization: a count column divided by a capacity column reachable through many-to-one relationships.
/// </summary>
public static class MetricRules
{
    /// <summary>Prefix of metrics the user adds (not scored).</summary>
    public const string CustomPrefix = "custom-";

    /// <summary>Industry convention for on time (D15/A15): less than 15 minutes late.</summary>
    public const int OnTimeThresholdMinutes = 15;

    private static readonly FrozenSet<string> PriceNames = new[] { "unitprice", "price", "saleprice", "amount" }.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> QuantityNames = new[] { "quantity", "qty", "units" }.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> DelayWords = new[] { "DLY", "DELAY" }.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> MinuteWords = new[] { "MIN", "MINS", "MINUTES" }.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> CountWords = new[] { "CNT", "COUNT", "PAX", "PASSENGERS" }.ToFrozenSet(StringComparer.Ordinal);
    private static readonly FrozenSet<string> CapacityWords = new[] { "CAP", "CAPACITY", "SEATS" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Proposes metrics for a schema.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (table roles from step 1).</param>
    /// <returns>Candidates in a stable order; empty when no rule applies.</returns>
    public static IReadOnlyList<MetricCandidate> Candidates(SchemaModel schema, GuidedSessionState state)
    {
        var tables = schema.Tables
            .Where(table => state.RoleOf(table.Name) == TableRole.Concept)
            .OrderBy(table => table.Name, StringComparer.Ordinal)
            .ToList();
        var candidates = new List<MetricCandidate>();
        candidates.AddRange(Sales(schema, state, tables));
        candidates.AddRange(Delay(tables));
        candidates.AddRange(Utilization(schema, state, tables));
        return candidates;
    }

    private static IEnumerable<MetricCandidate> Sales(SchemaModel schema, GuidedSessionState state, List<TableInfo> tables)
    {
        var line = tables
            .Select(table => (Table: table, Price: Find(table, IsPrice), Quantity: Find(table, IsQuantity)))
            .FirstOrDefault(found => found.Price is not null && found.Quantity is not null);
        if (line.Table is null)
        {
            yield break;
        }

        var table = line.Table.Name;
        var discount = Find(line.Table, column => IsNumeric(column) && NameNormalizer.Normalize(column.Name) == "discount");
        var amount = $"{SqlIdentifier.Reference(table, line.Price!.Name)} * {SqlIdentifier.Reference(table, line.Quantity!.Name)}";
        var revenue = discount is null
            ? $"SUM({amount})"
            : $"SUM({amount} * (1 - {SqlIdentifier.Reference(table, discount.Name)}))";
        var revenueReason = discount is null
            ? RuleReason.Of("metric.revenue", ("table", table), ("price", line.Price.Name), ("quantity", line.Quantity.Name))
            : RuleReason.Of("metric.revenueNet", ("table", table), ("price", line.Price.Name), ("quantity", line.Quantity.Name), ("discount", discount.Name));
        yield return new MetricCandidate(
            "revenue",
            "MT1",
            revenueReason,
            new MetricValue(discount is null ? "Revenue" : "Net Revenue", "Money earned from sales.", table, revenue, MetricFormat.Currency));
        yield return new MetricCandidate(
            "units-sold",
            "MT2",
            RuleReason.Of("metric.unitsSold", ("quantity", line.Quantity.Name), ("table", table)),
            new MetricValue("Units Sold", "Number of units sold.", table, $"SUM({SqlIdentifier.Reference(table, line.Quantity.Name)})", MetricFormat.Number));

        var parent = ParentOf(schema, state, table);
        if (parent is not null)
        {
            yield return new MetricCandidate(
                "average-order-value",
                "MT3",
                RuleReason.Of("metric.averageOrderValue", ("table", table), ("parent", parent.ToTable)),
                new MetricValue(
                    "Average Order Value",
                    "Average revenue per order.",
                    table,
                    $"{revenue} / COUNT(DISTINCT {SqlIdentifier.Reference(table, parent.FromColumns[0])})",
                    MetricFormat.Currency));
        }
    }

    /// <summary>The referenced table this one's name starts with (InvoiceLine → Invoice, Order Details → Orders).</summary>
    private static ForeignKeyInfo? ParentOf(SchemaModel schema, GuidedSessionState state, string table) =>
        schema.ForeignKeys.FirstOrDefault(foreignKey =>
            string.Equals(foreignKey.FromTable, table, StringComparison.OrdinalIgnoreCase)
            && foreignKey is { IsSelfReference: false, FromColumns.Count: 1 }
            && state.RoleOf(foreignKey.ToTable) == TableRole.Concept
            && NameNormalizer.Normalize(table).StartsWith(NameNormalizer.Singularize(NameNormalizer.Normalize(foreignKey.ToTable)), StringComparison.Ordinal));

    private static IEnumerable<MetricCandidate> Delay(List<TableInfo> tables)
    {
        var found = tables
            .Select(table => (Table: table, Column: Find(table, column => IsNumeric(column) && HasWords(column, DelayWords) && HasWords(column, MinuteWords))))
            .FirstOrDefault(match => match.Column is not null);
        if (found.Table is null)
        {
            yield break;
        }

        var reference = SqlIdentifier.Reference(found.Table.Name, found.Column!.Name);
        var threshold = OnTimeThresholdMinutes.ToString(CultureInfo.InvariantCulture);
        yield return new MetricCandidate(
            "on-time-performance",
            "MT5",
            RuleReason.Of("metric.onTime", ("column", found.Column.Name), ("threshold", threshold)),
            new MetricValue(
                $"On-Time Performance ({threshold} min)",
                $"Share of rows less than {threshold} minutes late.",
                found.Table.Name,
                $"100.0 * SUM(CASE WHEN {reference} < {threshold} THEN 1 ELSE 0 END) / COUNT(*)",
                MetricFormat.Percent));
        yield return new MetricCandidate(
            "average-delay",
            "MT6",
            RuleReason.Of("metric.averageDelay", ("column", found.Column.Name)),
            new MetricValue("Average Delay", "Average delay over all rows, including those on time.", found.Table.Name, $"AVG({reference})", MetricFormat.Minutes));
    }

    private static IEnumerable<MetricCandidate> Utilization(SchemaModel schema, GuidedSessionState state, List<TableInfo> tables)
    {
        foreach (var table in tables)
        {
            var count = Find(table, column => IsNumeric(column) && !column.IsPrimaryKey && HasWords(column, CountWords));
            if (count is null)
            {
                continue;
            }

            foreach (var capacityTable in tables)
            {
                var capacity = Find(capacityTable, column => IsNumeric(column) && HasWords(column, CapacityWords));
                if (capacity is null || JoinPlanner.Plan(schema, state, table.Name, [capacityTable.Name]).Error is not null)
                {
                    continue;
                }

                yield return new MetricCandidate(
                    "load-factor",
                    "MT4",
                    RuleReason.Of("metric.utilization", ("count", count.Name), ("capacity", capacity.Name)),
                    new MetricValue(
                        "Load Factor",
                        "Share of the capacity that was used.",
                        table.Name,
                        $"100.0 * SUM({SqlIdentifier.Reference(table.Name, count.Name)}) / SUM({SqlIdentifier.Reference(capacityTable.Name, capacity.Name)})",
                        MetricFormat.Percent));
                yield break;
            }
        }
    }

    private static ColumnInfo? Find(TableInfo table, Func<ColumnInfo, bool> predicate) => table.Columns.FirstOrDefault(predicate);

    private static bool IsPrice(ColumnInfo column)
    {
        var name = NameNormalizer.Normalize(column.Name);
        return IsNumeric(column) && (PriceNames.Contains(name) || name.EndsWith("price", StringComparison.Ordinal));
    }

    private static bool IsQuantity(ColumnInfo column)
    {
        var name = NameNormalizer.Normalize(column.Name);
        return IsNumeric(column) && (QuantityNames.Contains(name) || name.EndsWith("quantity", StringComparison.Ordinal));
    }

    private static bool IsNumeric(ColumnInfo column) =>
        SqlTypeMapper.ToXsd(column.DeclaredType) is XsdDatatype.XsdInteger or XsdDatatype.XsdDecimal or XsdDatatype.XsdDouble;

    private static bool HasWords(ColumnInfo column, FrozenSet<string> words) =>
        NamingRules.SplitWords(column.Name).Any(word => words.Contains(word.ToUpperInvariant()));
}
