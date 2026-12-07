using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TablesToMeaning.Domain.Knowledge;

/// <summary>The object of a triple: an IRI or a typed literal.</summary>
/// <param name="Value">The IRI, or the literal's lexical form.</param>
/// <param name="Datatype">The literal's datatype IRI; null for an IRI.</param>
public sealed record GraphTerm(string Value, string? Datatype = null)
{
    /// <summary>Gets a value indicating whether the term is an IRI.</summary>
    public bool IsIri => Datatype is null;

    /// <summary>Creates an IRI term.</summary>
    /// <param name="iri">The IRI.</param>
    /// <returns>The term.</returns>
    public static GraphTerm Iri(string iri) => new(iri);

    /// <summary>Creates a literal term.</summary>
    /// <param name="lexical">The lexical form.</param>
    /// <param name="datatype">The datatype IRI.</param>
    /// <returns>The term.</returns>
    public static GraphTerm Literal(string lexical, string datatype) => new(lexical, datatype);

    /// <summary>Writes the term in N-Triples syntax.</summary>
    /// <returns>The N-Triples form.</returns>
    public string ToNTriples() => IsIri ? $"<{Value}>" : $"\"{Escape(Value)}\"^^<{Datatype}>";

    private static string Escape(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(character switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '\n' => "\\n",
                '\r' => "\\r",
                _ => character.ToString(),
            });
        }

        return builder.ToString();
    }
}

/// <summary>A triple with an IRI subject and predicate.</summary>
/// <param name="Subject">Subject IRI.</param>
/// <param name="Predicate">Predicate IRI.</param>
/// <param name="Value">Object (named <c>Value</c> because <c>Object</c> is a type name).</param>
public sealed record GraphTriple(string Subject, string Predicate, GraphTerm Value)
{
    private const int IdLength = 16;

    /// <summary>Gets a stable identifier: the first 16 hex digits of the SHA-256 of the N-Triples line.</summary>
    public string Id => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(ToNTriples())))[..IdLength];

    /// <summary>Writes the triple as one N-Triples line (without the line break).</summary>
    /// <returns>The line.</returns>
    public string ToNTriples() => string.Create(CultureInfo.InvariantCulture, $"<{Subject}> <{Predicate}> {Value.ToNTriples()} .");
}
