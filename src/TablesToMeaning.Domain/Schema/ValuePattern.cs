namespace TablesToMeaning.Domain.Schema;

/// <summary>A recognizable shape of the values in a column.</summary>
public enum ValuePattern
{
    /// <summary>No specific pattern.</summary>
    None,

    /// <summary>Email addresses.</summary>
    Email,

    /// <summary>ISO-8601 dates or date-times.</summary>
    Date,

    /// <summary>ISO 3166-1 alpha-2 country codes.</summary>
    IsoCountryCode,

    /// <summary>Three-letter upper-case codes (for example currencies or airports).</summary>
    ThreeLetterCode,

    /// <summary>Positive integer identifiers.</summary>
    NumericId,
}
