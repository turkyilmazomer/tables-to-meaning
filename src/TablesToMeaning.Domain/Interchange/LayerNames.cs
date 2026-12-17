using System.Globalization;
using TablesToMeaning.Domain.Guided.Rules;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Domain.Interchange;

/// <summary>
/// The snake_case names the semantic layers use: a table gets its concept's business label (<c>Flight Leg</c> gives
/// <c>flight_leg</c>) or, for a link table, its own name; a join gets the relationship's name. Unique whatever the
/// labels are, and the same in every layer, so an element can be found in each file.
/// </summary>
public sealed class LayerNames
{
    /// <summary>The app runs without culture data, where Unicode normalization does not take letters apart.</summary>
    private const string Marked = "çğıöşüâîûáàäãåéèêëíìïñóòôõøúùýÇĞİÖŞÜÂÎÛÁÀÄÃÅÉÈÊËÍÌÏÑÓÒÔÕØÚÙÝ";
    private const string Plain = "cgiosuaiuaaaaaeeeeiiinooooouuyCGIOSUAIUAAAAAEEEEIIINOOOOOUUY";

    private readonly Dictionary<string, string> _byTable = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _byForeignKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _handles = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="LayerNames"/> class.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="ontology">The ontology.</param>
    public LayerNames(SchemaModel schema, OntologyModel ontology)
    {
        var labels = ontology.Classes.ToDictionary(ontClass => ontClass.SourceTable, ontClass => ontClass.Label, StringComparer.OrdinalIgnoreCase);
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in schema.Tables.Select(table => table.Name).Order(StringComparer.Ordinal))
        {
            _byTable[table] = Unique(Snake(labels.GetValueOrDefault(table, table)), tables);
        }

        foreach (var group in schema.ForeignKeys.OrderBy(foreignKey => foreignKey.Id, StringComparer.Ordinal).GroupBy(foreignKey => foreignKey.FromTable, StringComparer.OrdinalIgnoreCase))
        {
            // A handle becomes a column of the table in Wren's manifest, so it must differ from the real columns too.
            var taken = (schema.FindTable(group.Key)?.Columns ?? []).Select(column => column.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var foreignKey in group)
            {
                var handle = Unique(Verb(foreignKey, ontology), taken);
                _handles[foreignKey.Id] = handle;
                _byForeignKey[foreignKey.Id] = $"{Of(foreignKey.FromTable)}_{handle}";
            }
        }
    }

    /// <summary>The name of a table.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The name.</returns>
    public string Of(string table) => _byTable[table];

    /// <summary>The name of a join.</summary>
    /// <param name="foreignKey">The foreign key behind it.</param>
    /// <returns>The name, for example <c>scheduled_flight_departs_from</c>.</returns>
    public string Of(ForeignKeyInfo foreignKey) => _byForeignKey[foreignKey.Id];

    /// <summary>The join's name seen from its table, for example <c>departs_from</c>.</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <returns>The name.</returns>
    public string Handle(ForeignKeyInfo foreignKey) => _handles[foreignKey.Id];

    /// <summary>The name of a metric: its id without the <c>metric.</c> prefix.</summary>
    /// <param name="metric">The metric.</param>
    /// <returns>The name.</returns>
    public static string Of(OntMetric metric) => Snake(metric.Id[(metric.Id.IndexOf('.', StringComparison.Ordinal) + 1)..]);

    /// <summary>Writes a name in snake_case (ASCII letters, digits and underscores, a letter or underscore first).</summary>
    /// <param name="text">A label or an identifier.</param>
    /// <returns>The name.</returns>
    public static string Snake(string text)
    {
        var name = string.Join('_', NamingRules.SplitWords(Ascii(text))
            .Select(word => string.Concat(word.Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant())
            .Where(word => word.Length > 0));
        return name.Length == 0 || char.IsAsciiDigit(name[0]) ? "_" + name : name;
    }

    /// <summary>The relationship behind a foreign key, if the ontology has one.</summary>
    /// <param name="foreignKey">The foreign key.</param>
    /// <param name="ontology">The ontology.</param>
    /// <returns>The relationship.</returns>
    internal static OntObjectProperty? PropertyOf(ForeignKeyInfo foreignKey, OntologyModel ontology) =>
        ontology.ObjectProperties.FirstOrDefault(property => property.Source == ObjectPropertySource.ForeignKey && property.SourceForeignKeyId == foreignKey.Id);

    private static string Verb(ForeignKeyInfo foreignKey, OntologyModel ontology)
    {
        var columns = string.Join('_', foreignKey.FromColumns.Select(Snake)) + "_ref";
        var label = PropertyOf(foreignKey, ontology)?.Label;

        // An undecided relationship is labelled with its tables ("A → B"), which is no name.
        return label is null || label.Contains('→', StringComparison.Ordinal) ? columns : Snake(label);
    }

    /// <summary>Letters with marks as their plain letters (Müşteri → Musteri), so a label in Turkish or French stays readable.</summary>
    private static string Ascii(string text) => string.Concat(text.Select(character =>
        Marked.IndexOf(character, StringComparison.Ordinal) is >= 0 and var index ? Plain[index] : character));

    private static string Unique(string name, HashSet<string> taken)
    {
        var candidate = name;
        var suffix = 1;
        while (!taken.Add(candidate))
        {
            suffix++;
            candidate = string.Create(CultureInfo.InvariantCulture, $"{name}_{suffix}");
        }

        return candidate;
    }
}
