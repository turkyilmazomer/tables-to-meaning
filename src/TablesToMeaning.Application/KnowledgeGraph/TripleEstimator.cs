using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Domain.Mapping;

namespace TablesToMeaning.Application.KnowledgeGraph;

/// <summary>
/// Estimates how many triples the mapping will materialize before running it: per triples map, the table's rows times
/// one class triple plus, per predicate-object map, the share of rows whose columns are filled (from the profiles).
/// </summary>
public static class TripleEstimator
{
    /// <summary>Estimates the asserted triples.</summary>
    /// <param name="mapping">The mapping.</param>
    /// <param name="schema">Schema and profiles.</param>
    /// <returns>The estimate.</returns>
    public static long Estimate(MappingModel mapping, SessionSchema schema)
    {
        double total = 0;
        foreach (var map in mapping.TriplesMaps)
        {
            var rows = schema.Schema.FindTable(map.Table)?.RowCount ?? 0;
            var perRow = (map.ClassIri is null ? 0 : 1) + map.PredicateObjects.Sum(objectMap => FilledShare(schema, map.Table, ColumnsOf(objectMap)));
            total += rows * perRow;
        }

        return (long)Math.Ceiling(total);
    }

    private static IEnumerable<string> ColumnsOf(PredicateObjectMap objectMap) => objectMap.Kind switch
    {
        ObjectMapKind.Column => [objectMap.Column!],
        ObjectMapKind.Template => objectMap.Template!.Columns,
        _ => [],
    };

    /// <summary>Share of rows where every column is filled; approximated by the least filled column.</summary>
    private static double FilledShare(SessionSchema schema, string table, IEnumerable<string> columns)
    {
        var profile = schema.Profiles.FirstOrDefault(candidate => string.Equals(candidate.Table, table, StringComparison.OrdinalIgnoreCase));
        var shares = columns
            .Select(column => profile?.Columns.FirstOrDefault(candidate => string.Equals(candidate.Column, column, StringComparison.OrdinalIgnoreCase)))
            .Select(columnProfile => columnProfile is null ? 1 : 1 - columnProfile.NullRatio)
            .ToList();
        return shares.Count == 0 ? 1 : shares.Min();
    }
}
