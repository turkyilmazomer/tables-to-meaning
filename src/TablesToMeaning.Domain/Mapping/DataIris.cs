using System.Globalization;
using System.Text;

namespace TablesToMeaning.Domain.Mapping;

/// <summary>
/// IRIs of individuals: <c>{namespace}data/{ClassId}/{key}</c>, composite keys joined with <c>;</c>. Key values are
/// made IRI-safe as R2RML templates do: ASCII characters other than letters, digits and <c>-._~</c> are
/// percent-encoded (UTF-8); other characters are kept.
/// </summary>
public static class DataIris
{
    /// <summary>Separator between the values of a composite key.</summary>
    public const char KeySeparator = ';';

    private const string Unreserved = "-._~";

    /// <summary>Returns the namespace of individuals for an ontology namespace.</summary>
    /// <param name="baseIri">The ontology namespace (ends with <c>/</c> or <c>#</c>).</param>
    /// <returns>The data namespace (ends with <c>/</c>).</returns>
    public static string DataNamespace(string baseIri) => baseIri.TrimEnd('#', '/') + "/data/";

    /// <summary>Builds the IRI of an individual.</summary>
    /// <param name="dataNamespace">The data namespace.</param>
    /// <param name="classId">The class local name.</param>
    /// <param name="keyValues">Key values in key order.</param>
    /// <returns>The IRI.</returns>
    public static string Individual(string dataNamespace, string classId, IEnumerable<string> keyValues) =>
        $"{dataNamespace}{classId}/{string.Join(KeySeparator, keyValues.Select(Encode))}";

    /// <summary>Makes a value IRI-safe.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The encoded value.</returns>
    public static string Encode(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsAsciiLetterOrDigit(character) || Unreserved.Contains(character, StringComparison.Ordinal) || character > '\u007f')
            {
                builder.Append(character);
                continue;
            }

            foreach (var octet in Encoding.UTF8.GetBytes(character.ToString()))
            {
                builder.Append('%').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}
