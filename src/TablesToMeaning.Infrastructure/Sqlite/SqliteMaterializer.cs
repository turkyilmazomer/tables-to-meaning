using System.Globalization;
using System.Text.RegularExpressions;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Knowledge;
using TablesToMeaning.Domain.Mapping;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Shapes;

namespace TablesToMeaning.Infrastructure.Sqlite;

/// <summary>
/// Applies the R2RML mapping: runs each triples map's logical table through the SQL guard (reading only its table)
/// and turns every row into triples. Rows without a key are skipped; null values produce no triple. A value that does
/// not fit its declared datatype is kept as an <c>xsd:string</c> literal, so SHACL reports it instead of it vanishing.
/// Stops at the limit.
/// </summary>
internal sealed partial class SqliteMaterializer(ISqlGuardedExecutor guard, KnowledgeGraphSettings settings) : IMaterializer
{
    public async Task<MaterializationResult> MaterializeAsync(string databasePath, MappingModel mapping, long limit, CancellationToken cancellationToken)
    {
        var triples = new HashSet<GraphTriple>();
        foreach (var map in mapping.TriplesMaps)
        {
            var policy = new GuardPolicy([map.Table], settings.QueryTimeout, int.MaxValue);
            await foreach (var row in guard.StreamAsync(databasePath, map.Sql, policy, cancellationToken))
            {
                var subject = Expand(mapping.DataNamespace, map.Subject, row);
                if (subject is null)
                {
                    continue;
                }

                foreach (var triple in TriplesOf(mapping.DataNamespace, map, subject, row))
                {
                    triples.Add(triple);
                    if (triples.Count >= limit)
                    {
                        return new MaterializationResult([.. triples], true);
                    }
                }
            }
        }

        return new MaterializationResult([.. triples], false);
    }

    private static IEnumerable<GraphTriple> TriplesOf(string dataNamespace, TriplesMap map, string subject, GuardedRow row)
    {
        if (map.ClassIri is { } classIri)
        {
            yield return new GraphTriple(subject, RdfVocabulary.Type, GraphTerm.Iri(classIri));
        }

        foreach (var objectMap in map.PredicateObjects)
        {
            var value = objectMap.Kind switch
            {
                ObjectMapKind.Constant => GraphTerm.Iri(objectMap.Constant!),
                ObjectMapKind.Template => Expand(dataNamespace, objectMap.Template!, row) is { } iri ? GraphTerm.Iri(iri) : null,
                _ => Literal(ValueOf(row, objectMap.Column!), objectMap.Datatype ?? XsdDatatype.XsdString),
            };
            if (value is not null)
            {
                yield return new GraphTriple(subject, objectMap.PredicateIri, value);
            }
        }
    }

    /// <summary>Fills an IRI template; null when a key value is missing.</summary>
    private static string? Expand(string dataNamespace, IriTemplate template, GuardedRow row)
    {
        var values = template.Columns.Select(column => Text(ValueOf(row, column))).ToList();
        return values.Any(value => value is null) ? null : DataIris.Individual(dataNamespace, template.ClassId, values!);
    }

    private static object? ValueOf(GuardedRow row, string column)
    {
        for (var index = 0; index < row.Columns.Count; index++)
        {
            if (string.Equals(row.Columns[index], column, StringComparison.OrdinalIgnoreCase))
            {
                return row.Values[index];
            }
        }

        return null;
    }

    /// <summary>A typed literal, or an <c>xsd:string</c> literal when the value does not fit the datatype; null for null.</summary>
    private static GraphTerm? Literal(object? value, XsdDatatype datatype)
    {
        if (Text(value) is not { } text)
        {
            return null;
        }

        var lexical = Lexical(value!, text, datatype);
        return lexical is null
            ? GraphTerm.Literal(text, RdfVocabulary.XsdString)
            : GraphTerm.Literal(lexical, RdfVocabulary.Xsd + ShapeBuilder.XsdLocalName(datatype));
    }

    private static string? Lexical(object value, string text, XsdDatatype datatype) => datatype switch
    {
        XsdDatatype.XsdInteger => Integer(value),
        XsdDatatype.XsdDecimal => Decimal(value),
        XsdDatatype.XsdDouble => Double(value, text),
        XsdDatatype.XsdBoolean => Boolean(text),
        XsdDatatype.XsdDate => DateRegex().IsMatch(text) ? text : null,
        XsdDatatype.XsdDateTime => DateTimeRegex().IsMatch(text) ? text : null,
        _ => text,
    };

    private static string? Integer(object value) => value switch
    {
        long number => number.ToString(CultureInfo.InvariantCulture),
        double number when Math.Abs(number % 1) < double.Epsilon => ((long)number).ToString(CultureInfo.InvariantCulture),
        string text when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string? Decimal(object value) => value switch
    {
        long number => number.ToString(CultureInfo.InvariantCulture),
        double number => ((decimal)number).ToString(CultureInfo.InvariantCulture),
        string text when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string? Double(object value, string text)
    {
        if (value is long or double)
        {
            return Convert.ToDouble(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture);
        }

        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed.ToString("R", CultureInfo.InvariantCulture) : null;
    }

    private static string? Boolean(string text) => text.ToUpperInvariant() switch
    {
        "1" or "TRUE" => "true",
        "0" or "FALSE" => "false",
        _ => null,
    };

    private static string? Text(object? value) => value switch
    {
        null => null,
        byte[] => null,
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex DateRegex();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex DateTimeRegex();
}
