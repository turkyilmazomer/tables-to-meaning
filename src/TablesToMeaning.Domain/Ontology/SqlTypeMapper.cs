namespace TablesToMeaning.Domain.Ontology;

/// <summary>Maps declared SQL types to XSD datatypes, following SQLite type-affinity rules with a few common refinements.</summary>
public static class SqlTypeMapper
{
    /// <summary>Returns the XSD datatype for a declared column type.</summary>
    /// <param name="declaredType">The declared SQL type (may be empty).</param>
    /// <returns>The XSD datatype.</returns>
    public static XsdDatatype ToXsd(string declaredType)
    {
        var type = declaredType.Trim().ToUpperInvariant();
        return type switch
        {
            "" => XsdDatatype.XsdBase64Binary,
            _ when Contains(type, "DATETIME", "TIMESTAMP") => XsdDatatype.XsdDateTime,
            _ when Contains(type, "DATE") => XsdDatatype.XsdDate,
            _ when Contains(type, "BOOL", "BIT") => XsdDatatype.XsdBoolean,
            _ when Contains(type, "INT") => XsdDatatype.XsdInteger,
            _ when Contains(type, "CHAR", "CLOB", "TEXT") => XsdDatatype.XsdString,
            _ when Contains(type, "BLOB", "BINARY", "IMAGE") => XsdDatatype.XsdBase64Binary,
            _ when Contains(type, "REAL", "FLOA", "DOUB") => XsdDatatype.XsdDouble,
            _ => XsdDatatype.XsdDecimal,
        };
    }

    private static bool Contains(string type, params string[] fragments) =>
        fragments.Any(fragment => type.Contains(fragment, StringComparison.Ordinal));
}
