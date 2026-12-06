using System.Globalization;

namespace OntologyPlayground.Domain.Querying;

/// <summary>A query result: column names and rows of values (<see cref="long"/>, <see cref="double"/>, <see cref="string"/> or null).</summary>
/// <param name="Columns">Column names.</param>
/// <param name="Rows">Rows.</param>
public sealed record ResultTable(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows);

/// <summary>Whether a result matches the gold result, and why not.</summary>
/// <param name="Matched">The results match.</param>
/// <param name="Reason">Why they do not (null when they match).</param>
public sealed record ResultComparison(bool Matched, string? Reason);

/// <summary>
/// Compares a result with the gold query's result. Every gold column must match a different column of the result
/// (extra columns are allowed, column names and order are ignored); the rows must match as a multiset (row order is
/// ignored). Numbers match within a relative tolerance of 1e-4 or an absolute tolerance of 0.005 (gold queries round to
/// two decimals); text is compared trimmed and case-sensitively.
/// </summary>
public static class ResultComparer
{
    /// <summary>Relative tolerance for numbers.</summary>
    public const double RelativeTolerance = 1e-4;

    /// <summary>Absolute tolerance for numbers (half of the second decimal).</summary>
    public const double AbsoluteTolerance = 0.005;

    private const int NullRank = 0;
    private const int NumberRank = 1;
    private const int TextRank = 2;

    private static readonly IComparer<object?> ValueOrder = Comparer<object?>.Create(CompareValues);
    private static readonly IComparer<IReadOnlyList<object?>> RowOrder = Comparer<IReadOnlyList<object?>>.Create(CompareRows);

    /// <summary>Compares two results.</summary>
    /// <param name="gold">The gold result.</param>
    /// <param name="actual">The result to check.</param>
    /// <returns>The comparison.</returns>
    public static ResultComparison Compare(ResultTable gold, ResultTable actual)
    {
        if (gold.Rows.Count != actual.Rows.Count)
        {
            return new ResultComparison(false, $"Expected {gold.Rows.Count} row(s), got {actual.Rows.Count}.");
        }

        if (actual.Columns.Count < gold.Columns.Count)
        {
            return new ResultComparison(false, $"Expected at least {gold.Columns.Count} column(s), got {actual.Columns.Count}.");
        }

        var goldRows = Sorted(gold.Rows, [.. Enumerable.Range(0, gold.Columns.Count)]);
        return FindMapping(gold, actual, goldRows, [], 0)
            ? new ResultComparison(true, null)
            : new ResultComparison(false, "The values differ from the expected result.");
    }

    /// <summary>Tries every assignment of result columns to gold columns whose values match as a multiset (backtracking).</summary>
    private static bool FindMapping(ResultTable gold, ResultTable actual, List<IReadOnlyList<object?>> goldRows, List<int> mapping, int goldColumn)
    {
        if (goldColumn == gold.Columns.Count)
        {
            var projected = Sorted(actual.Rows, mapping);
            return goldRows.Zip(projected).All(pair => RowEquals(pair.First, pair.Second));
        }

        var goldValues = Column(gold.Rows, goldColumn);
        foreach (var candidate in Enumerable.Range(0, actual.Columns.Count).Where(index => !mapping.Contains(index)))
        {
            if (!SameValues(goldValues, Column(actual.Rows, candidate)))
            {
                continue;
            }

            mapping.Add(candidate);
            if (FindMapping(gold, actual, goldRows, mapping, goldColumn + 1))
            {
                return true;
            }

            mapping.RemoveAt(mapping.Count - 1);
        }

        return false;
    }

    private static List<object?> Column(IReadOnlyList<IReadOnlyList<object?>> rows, int index) =>
        [.. rows.Select(row => index < row.Count ? row[index] : null).Order(ValueOrder)];

    private static bool SameValues(List<object?> left, List<object?> right) => left.Zip(right).All(pair => ValueEquals(pair.First, pair.Second));

    private static List<IReadOnlyList<object?>> Sorted(IReadOnlyList<IReadOnlyList<object?>> rows, IReadOnlyList<int> columns) =>
        [.. rows.Select(row => (IReadOnlyList<object?>)[.. columns.Select(index => row[index])]).Order(RowOrder)];

    private static bool RowEquals(IReadOnlyList<object?> left, IReadOnlyList<object?> right) => left.Zip(right).All(pair => ValueEquals(pair.First, pair.Second));

    /// <summary>Two values are equal: both null, numbers within tolerance, or equal trimmed text.</summary>
    public static bool ValueEquals(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        if (AsNumber(left) is { } a && AsNumber(right) is { } b)
        {
            var difference = Math.Abs(a - b);
            return difference <= AbsoluteTolerance || difference <= RelativeTolerance * Math.Max(Math.Abs(a), Math.Abs(b));
        }

        return string.Equals(AsText(left), AsText(right), StringComparison.Ordinal);
    }

    private static double? AsNumber(object value) => value switch
    {
        long integer => integer,
        int integer => integer,
        double number => number,
        decimal number => (double)number,
        string text when double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };

    private static string AsText(object value) => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;

    /// <summary>Orders values: null, numbers by value, then text.</summary>
    private static int CompareValues(object? x, object? y)
    {
        var rank = Rank(x).CompareTo(Rank(y));
        if (rank != 0 || x is null || y is null)
        {
            return rank;
        }

        return AsNumber(x) is { } a && AsNumber(y) is { } b ? a.CompareTo(b) : string.CompareOrdinal(AsText(x), AsText(y));
    }

    private static int Rank(object? value) => value switch
    {
        null => NullRank,
        _ when AsNumber(value) is not null => NumberRank,
        _ => TextRank,
    };

    /// <summary>Orders rows column by column.</summary>
    private static int CompareRows(IReadOnlyList<object?> x, IReadOnlyList<object?> y) =>
        x.Zip(y).Select(pair => CompareValues(pair.First, pair.Second)).FirstOrDefault(result => result != 0);
}
