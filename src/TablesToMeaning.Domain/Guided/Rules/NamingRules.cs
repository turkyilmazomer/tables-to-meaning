using System.Text;
using TablesToMeaning.Domain.Naming;

namespace TablesToMeaning.Domain.Guided.Rules;

/// <summary>
/// Step 2 rules: N1 split PascalCase, camelCase, underscores, hyphens and spaces into words; N2 singularize the last word;
/// N3 capitalize each word, keeping short all-caps words (ID, URL); N4 propose the raw table name as a synonym when it differs.
/// No description is proposed (left to the user, and to the language model in M3).
/// </summary>
public static class NamingRules
{
    private const int MaxAcronymLength = 4;

    /// <summary>Proposes a label (and synonyms) for a table.</summary>
    /// <param name="table">The table name.</param>
    /// <returns>The proposed name.</returns>
    public static RuleOutcome Suggest(string table)
    {
        var label = Label(table);
        IReadOnlyList<string> synonyms = string.Equals(label, table, StringComparison.Ordinal) ? [] : [table];
        var reason = RuleReason.Of(string.Equals(label, table, StringComparison.Ordinal) ? "name.readable" : "name.split", ("table", table));
        return new RuleOutcome(new DecisionValue(Name: new NameValue(label, null, synonyms)), "N1-N4", [reason]);
    }

    /// <summary>Converts a table name to a readable singular label.</summary>
    /// <param name="table">The table name.</param>
    /// <returns>The label.</returns>
    public static string Label(string table)
    {
        var words = SplitWords(table);
        if (words.Count == 0)
        {
            return table;
        }

        words[^1] = SingularizeWord(words[^1]);
        return string.Join(' ', words.Select(Capitalize));
    }

    /// <summary>Splits an identifier into words at separators and case changes.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The words.</returns>
    public static List<string> SplitWords(string identifier)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        for (var index = 0; index < identifier.Length; index++)
        {
            var character = identifier[index];
            if (!char.IsLetterOrDigit(character))
            {
                Flush(words, current);
                continue;
            }

            if (current.Length > 0 && StartsNewWord(identifier, index))
            {
                Flush(words, current);
            }

            current.Append(character);
        }

        Flush(words, current);
        return words;
    }

    private static bool StartsNewWord(string identifier, int index)
    {
        var character = identifier[index];
        var previous = identifier[index - 1];
        var nextIsLower = index + 1 < identifier.Length && char.IsLower(identifier[index + 1]);
        return char.IsUpper(character) && (char.IsLower(previous) || char.IsDigit(previous) || (char.IsUpper(previous) && nextIsLower));
    }

    private static void Flush(List<string> words, StringBuilder current)
    {
        if (current.Length > 0)
        {
            words.Add(current.ToString());
            current.Clear();
        }
    }

    private static string SingularizeWord(string word)
    {
        var lower = word.ToLowerInvariant();
        var singular = NameNormalizer.Singularize(lower);
        if (string.Equals(singular, lower, StringComparison.Ordinal))
        {
            return word;
        }

        if (!lower.EndsWith("ies", StringComparison.Ordinal))
        {
            return word[..singular.Length];
        }

        var y = char.IsUpper(word[^1]) ? "Y" : "y";
        return word[..^"ies".Length] + y;
    }

    private static string Capitalize(string word)
    {
        if (word.Length <= MaxAcronymLength && word.All(char.IsUpper))
        {
            return word;
        }

        return char.ToUpperInvariant(word[0]) + word[1..];
    }
}
