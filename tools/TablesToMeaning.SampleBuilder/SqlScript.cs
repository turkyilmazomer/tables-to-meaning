using System.Text;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Splits a SQL script into complete statements using SQLite's own <c>sqlite3_complete</c>,
/// so quoting, comments and semicolons inside literals are handled exactly as SQLite does.
/// </summary>
internal static class SqlScript
{
    public static IEnumerable<string> SplitStatements(string script)
    {
        var buffer = new StringBuilder();
        using var reader = new StringReader(script);
        while (reader.ReadLine() is { } line)
        {
            buffer.AppendLine(line);
            if (SQLitePCL.raw.sqlite3_complete(buffer.ToString()) != 0)
            {
                var statement = buffer.ToString().Trim();
                buffer.Clear();
                if (!IsCommentOnly(statement))
                {
                    yield return statement;
                }
            }
        }

        if (!IsCommentOnly(buffer.ToString().Trim()))
        {
            throw new InvalidOperationException("SQL script ends with an incomplete statement.");
        }
    }

    private static bool IsCommentOnly(string text) =>
        text.Split('\n').All(line => line.Trim().Length == 0 || line.TrimStart().StartsWith("--", StringComparison.Ordinal));
}
