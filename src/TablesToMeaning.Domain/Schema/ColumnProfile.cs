namespace TablesToMeaning.Domain.Schema;

/// <summary>Statistics about the values of one column.</summary>
/// <param name="Column">Column name.</param>
/// <param name="NullRatio">Share of NULL values between 0 and 1.</param>
/// <param name="DistinctCount">Number of distinct non-null values.</param>
/// <param name="Min">Minimum value as text, or <see langword="null"/> (empty or binary column).</param>
/// <param name="Max">Maximum value as text, or <see langword="null"/> (empty or binary column).</param>
/// <param name="TopValues">Up to five most frequent values, most frequent first.</param>
/// <param name="Pattern">Detected value pattern.</param>
public sealed record ColumnProfile(
    string Column,
    double NullRatio,
    long DistinctCount,
    string? Min,
    string? Max,
    IReadOnlyList<string> TopValues,
    ValuePattern Pattern);

/// <summary>Column profiles of one table.</summary>
/// <param name="Table">Table name.</param>
/// <param name="RowCount">Number of rows.</param>
/// <param name="Columns">Profiles in column declaration order.</param>
public sealed record TableProfile(string Table, long RowCount, IReadOnlyList<ColumnProfile> Columns);
