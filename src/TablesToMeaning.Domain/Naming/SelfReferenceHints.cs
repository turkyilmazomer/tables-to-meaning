namespace TablesToMeaning.Domain.Naming;

/// <summary>
/// Name hints for columns that point back to their own table (hierarchies and sequences), for example
/// <c>ReportsTo</c>, <c>ParentId</c>, <c>ManagerId</c> or <c>SUPV_EMP</c>. A hint alone never creates a relationship:
/// the values must also exist in the table's own key.
/// </summary>
public static class SelfReferenceHints
{
    private static readonly string[] Tokens =
    [
        "parent", "prnt", "manager", "mgr", "reportsto", "rptto", "supervisor", "supv", "superior", "boss",
        "lead", "head", "mentor", "predecessor", "prev", "successor", "next", "replaces", "mergedinto", "master",
    ];

    /// <summary>Returns the hint a column name contains, or <see langword="null"/>.</summary>
    /// <param name="columnName">The column name.</param>
    /// <returns>The matching hint token.</returns>
    public static string? Match(string columnName)
    {
        var normalized = NameNormalizer.Normalize(columnName);
        return Tokens.FirstOrDefault(token => normalized.Contains(token, StringComparison.Ordinal));
    }
}
