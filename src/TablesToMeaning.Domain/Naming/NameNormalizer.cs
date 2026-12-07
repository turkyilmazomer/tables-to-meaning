using System.Text;

namespace TablesToMeaning.Domain.Naming;

/// <summary>Normalizes identifiers so that <c>customer_id</c>, <c>CustomerId</c> and <c>CUSTOMERID</c> compare equal.</summary>
public static class NameNormalizer
{
    /// <summary>Lower-cases and removes every character that is not a letter or digit.</summary>
    /// <param name="name">The identifier.</param>
    /// <returns>The normalized key.</returns>
    public static string Normalize(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var character in name.Where(char.IsLetterOrDigit))
        {
            builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    /// <summary>Reduces a normalized English plural to its singular form using simple suffix rules.</summary>
    /// <param name="normalized">A normalized (lower-case, alphanumeric) word.</param>
    /// <returns>The singular form, or the input when no rule applies.</returns>
    public static string Singularize(string normalized)
    {
        if (normalized.EndsWith("ies", StringComparison.Ordinal) && normalized.Length > "ies".Length)
        {
            return normalized[..^"ies".Length] + "y";
        }

        if (EndsWithAny(normalized, "sses", "shes", "ches", "xes"))
        {
            return normalized[..^"es".Length];
        }

        if (normalized.EndsWith('s') && !EndsWithAny(normalized, "ss", "us", "is") && normalized.Length > 1)
        {
            return normalized[..^1];
        }

        return normalized;
    }

    private static bool EndsWithAny(string value, params string[] suffixes) =>
        suffixes.Any(suffix => value.EndsWith(suffix, StringComparison.Ordinal));
}
