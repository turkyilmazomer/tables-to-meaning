namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>Ingest limits (PLAN.md M1: 20 MB, 100 tables).</summary>
public sealed class IngestOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Ingest";

    /// <summary>Bytes in one mebibyte.</summary>
    public const long BytesPerMegabyte = 1024 * 1024;

    private const long DefaultMaxMegabytes = 20;
    private const int DefaultMaxTables = 100;
    private const long DefaultMaxTotalRows = 2_000_000;

    /// <summary>Gets or sets the maximum database file size in bytes.</summary>
    public long MaxFileBytes { get; set; } = DefaultMaxMegabytes * BytesPerMegabyte;

    /// <summary>Gets or sets the maximum number of user tables.</summary>
    public int MaxTables { get; set; } = DefaultMaxTables;

    /// <summary>Gets or sets the most rows all tables may hold together.</summary>
    public long MaxTotalRows { get; set; } = DefaultMaxTotalRows;
}
