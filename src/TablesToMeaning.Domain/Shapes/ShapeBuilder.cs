using System.Globalization;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Shapes;

/// <summary>
/// Builds SHACL shapes from the schema, the profiles and the ontology. Declared rules (NOT NULL, type, foreign key,
/// functional, UNIQUE) are violations. Rules inferred from the data are warnings (a column filled in at least 95% of
/// rows, a value pattern followed by at least 95% of values) or information (no negative values); a gap in them may
/// have a real meaning, which the quality panel says.
/// </summary>
public static class ShapeBuilder
{
    /// <summary>Share of rows that must be filled before a nullable column counts as usually filled.</summary>
    public const double UsuallyFilledShare = 0.95;

    private static readonly Dictionary<ValuePattern, string> Patterns = new()
    {
        [ValuePattern.Email] = @"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$",
        [ValuePattern.Date] = @"^\d{4}-\d{2}-\d{2}",
        [ValuePattern.IsoCountryCode] = "^[A-Z]{2}$",
        [ValuePattern.ThreeLetterCode] = "^[A-Z]{3}$",
    };

    /// <summary>Builds the shapes.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="profiles">Column profiles.</param>
    /// <param name="ontology">The ontology.</param>
    /// <returns>The shapes.</returns>
    public static ShapeModel Build(SchemaModel schema, IReadOnlyList<TableProfile> profiles, OntologyModel ontology)
    {
        var shapes = new List<NodeShape>();
        foreach (var ontClass in ontology.Classes.OrderBy(ontClass => ontClass.Id, StringComparer.Ordinal))
        {
            var table = schema.FindTable(ontClass.SourceTable);
            if (table is not null && ShapeOf(schema, profiles, ontology, ontClass, table) is { } shape)
            {
                shapes.Add(shape);
            }
        }

        return new ShapeModel(ontology.BaseIri.TrimEnd('#', '/') + "/shapes#", shapes);
    }

    private static NodeShape? ShapeOf(SchemaModel schema, IReadOnlyList<TableProfile> profiles, OntologyModel ontology, OntClass ontClass, TableInfo table)
    {
        var dataProperties = ontology.DataProperties
            .Where(property => property.DomainClassId == ontClass.Id && property.Range != XsdDatatype.XsdBase64Binary)
            .ToList();
        string? targetClass = ontology.BaseIri + ontClass.Id;
        string? targetSubjects = null;
        if (ontClass.Role == TableRole.Enumeration)
        {
            var primaryKey = table.GetPrimaryKey();
            var key = primaryKey.Count > 0 ? primaryKey[0] : null;
            var keyProperty = key is null ? null : dataProperties.FirstOrDefault(property => string.Equals(property.SourceColumn, key.Name, StringComparison.OrdinalIgnoreCase));
            if (keyProperty is null)
            {
                return null;
            }

            (targetClass, targetSubjects) = (null, ontology.BaseIri + keyProperty.Id);
        }

        var foreignKeyColumns = schema.ForeignKeys
            .Where(foreignKey => string.Equals(foreignKey.FromTable, table.Name, StringComparison.OrdinalIgnoreCase))
            .SelectMany(foreignKey => foreignKey.FromColumns)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var profile = profiles.FirstOrDefault(candidate => string.Equals(candidate.Table, table.Name, StringComparison.OrdinalIgnoreCase));
        var constraints = new List<PropertyConstraint>();
        foreach (var property in dataProperties)
        {
            var column = table.FindColumn(property.SourceColumn);
            if (column is not null)
            {
                var columnProfile = profile?.Columns.FirstOrDefault(candidate => string.Equals(candidate.Column, column.Name, StringComparison.OrdinalIgnoreCase));
                constraints.AddRange(ColumnConstraints(ontology.BaseIri + property.Id, column, property.Range, columnProfile, foreignKeyColumns.Contains(column.Name)));
            }
        }

        constraints.AddRange(RelationshipConstraints(ontology, ontClass));
        var shapeId = ontClass.Id;
        var numbered = constraints
            .Select((constraint, index) => constraint with { Id = $"{shapeId}.{(index + 1).ToString("00", CultureInfo.InvariantCulture)}" })
            .ToList();
        return new NodeShape(shapeId, ontClass.Id, targetClass, targetSubjects, table.Name, numbered);
    }

    private static IEnumerable<PropertyConstraint> ColumnConstraints(string path, ColumnInfo column, XsdDatatype range, ColumnProfile? profile, bool isForeignKey) =>
        profile is null
            ? DeclaredConstraints(path, column, range)
            : DeclaredConstraints(path, column, range).Concat(ProfileConstraints(path, column, range, profile, isForeignKey));

    private static IEnumerable<PropertyConstraint> DeclaredConstraints(string path, ColumnInfo column, XsdDatatype range)
    {
        if (!column.IsNullable)
        {
            yield return new PropertyConstraint(string.Empty, path, column.Name, ConstraintSource.NotNull, ShapeSeverity.Violation, MinCount: 1);
        }

        yield return new PropertyConstraint(string.Empty, path, column.Name, ConstraintSource.DeclaredType, ShapeSeverity.Violation, DatatypeIri: RdfVocabulary.Xsd + XsdLocalName(range));
        if (column is { IsUnique: true, IsPrimaryKey: false })
        {
            yield return new PropertyConstraint(string.Empty, path, column.Name, ConstraintSource.Unique, ShapeSeverity.Violation);
        }
    }

    private static IEnumerable<PropertyConstraint> ProfileConstraints(string path, ColumnInfo column, XsdDatatype range, ColumnProfile profile, bool isForeignKey)
    {
        if (IsUsuallyFilled(column, profile))
        {
            yield return new PropertyConstraint(string.Empty, path, column.Name, ConstraintSource.ProfileUsuallyFilled, ShapeSeverity.Warning, MinCount: 1, FilledShare: 1 - profile.NullRatio);
        }

        if (Patterns.TryGetValue(profile.Pattern, out var pattern) && range == XsdDatatype.XsdString)
        {
            yield return new PropertyConstraint(string.Empty, path, column.Name, ConstraintSource.ProfilePattern, ShapeSeverity.Warning, Pattern: pattern);
        }

        if (IsNumeric(range) && !column.IsPrimaryKey && !isForeignKey && IsNeverNegative(profile))
        {
            yield return new PropertyConstraint(string.Empty, path, column.Name, ConstraintSource.ProfileNonNegative, ShapeSeverity.Info, MinInclusive: 0);
        }
    }

    /// <summary>
    /// Relationships whose subject is this class: the object's class (for a value list, a concept of that list's scheme),
    /// and at most one object when functional.
    /// </summary>
    private static IEnumerable<PropertyConstraint> RelationshipConstraints(OntologyModel ontology, OntClass ontClass)
    {
        var enumerations = ontology.Classes.Where(candidate => candidate.Role == TableRole.Enumeration).Select(candidate => candidate.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var property in ontology.ObjectProperties.Where(property => property.DomainClassId == ontClass.Id && property.Source != ObjectPropertySource.Chain))
        {
            var path = ontology.BaseIri + property.Id;
            var valueList = enumerations.Contains(property.RangeClassId);
            var range = valueList ? RdfVocabulary.SkosConcept : ontology.BaseIri + property.RangeClassId;
            var scheme = valueList ? ontology.BaseIri + property.RangeClassId : null;
            yield return new PropertyConstraint(string.Empty, path, null, ConstraintSource.ForeignKey, ShapeSeverity.Violation, ClassIri: range, SchemeIri: scheme);
            if (property.Characteristics.Contains(PropertyCharacteristic.Functional))
            {
                yield return new PropertyConstraint(string.Empty, path, null, ConstraintSource.Functional, ShapeSeverity.Violation, MaxCount: 1);
            }
        }
    }

    private static bool IsUsuallyFilled(ColumnInfo column, ColumnProfile profile) =>
        column.IsNullable && profile.NullRatio > 0 && profile.NullRatio <= 1 - UsuallyFilledShare;

    private static bool IsNeverNegative(ColumnProfile profile) =>
        decimal.TryParse(profile.Min, NumberStyles.Float, CultureInfo.InvariantCulture, out var minimum) && minimum >= 0;

    private static bool IsNumeric(XsdDatatype range) => range is XsdDatatype.XsdInteger or XsdDatatype.XsdDecimal or XsdDatatype.XsdDouble;

    /// <summary>The XSD local name of a datatype (<c>integer</c>, <c>dateTime</c>, …).</summary>
    /// <param name="datatype">The datatype.</param>
    /// <returns>The local name.</returns>
    public static string XsdLocalName(XsdDatatype datatype) => datatype switch
    {
        XsdDatatype.XsdString => "string",
        XsdDatatype.XsdInteger => "integer",
        XsdDatatype.XsdDecimal => "decimal",
        XsdDatatype.XsdDouble => "double",
        XsdDatatype.XsdBoolean => "boolean",
        XsdDatatype.XsdDate => "date",
        XsdDatatype.XsdDateTime => "dateTime",
        _ => "base64Binary",
    };
}
