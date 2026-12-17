using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Domain.Interchange;

namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>Writes Ossie models as YAML and Wren manifests as JSON.</summary>
internal sealed class SemanticModelWriter : ISemanticModelWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private const string Guidance = "Use the metrics as they are defined here instead of writing your own formula.";

    public string ToOssieYaml(OssieModel model) => new YamlText()
        .Entry("version", OssieModel.Version)
        .Entry("name", model.Name)
        .Entry("description", model.Description)
        .Map("ai_context", context => context.Entry("instructions", Guidance))
        .Items("datasets", model.Datasets, Dataset)
        .Items("relationships", model.Relationships, Relationship)
        .Items("metrics", model.Metrics, Metric)
        .ToString();

    public string ToMdlJson(MdlManifest manifest) => JsonSerializer.Serialize(
        new
        {
            Catalog = "wren",
            Schema = "public",
            manifest.LayoutVersion,
            Models = manifest.Models.Select(model => new
            {
                model.Name,
                TableReference = new { Catalog = manifest.Database, Schema = "main", model.Table },
                Columns = model.Columns.Select(column => new
                {
                    column.Name,
                    column.Type,
                    column.Relationship,
                    IsCalculated = column.Expression is null ? (bool?)null : true,
                    column.Expression,
                    NotNull = column.NotNull ? true : (bool?)null,
                    Properties = Described(column.Description),
                }),
                PrimaryKey = Key(model.PrimaryKey),
                Properties = Described(model.Description),
            }),
            Relationships = manifest.Relationships.Select(relationship => new
            {
                relationship.Name,
                Models = new[] { relationship.From, relationship.To },
                JoinType = "MANY_TO_ONE",
                relationship.Condition,
                Properties = Described(relationship.Description),
            }),
            Cubes = manifest.Cubes.Select(cube => new { cube.Name, cube.BaseObject, cube.Measures }),
        },
        Json) + "\n";

    private static object? Key(IReadOnlyList<string> columns) => columns.Count switch
    {
        0 => null,
        1 => columns[0],
        _ => columns,
    };

    private static object? Described(string? description) => description is null ? null : new { Description = description };

    private static void Dataset(YamlText yaml, OssieDataset dataset)
    {
        yaml.Entry("name", dataset.Name)
            .Entry("source", dataset.Source)
            .Texts("primary_key", dataset.PrimaryKey)
            .Entry("description", dataset.Description);
        if (dataset.Synonyms.Count > 0 || dataset.Instructions is not null)
        {
            yaml.Map("ai_context", context => context.Entry("instructions", dataset.Instructions).Texts("synonyms", dataset.Synonyms));
        }

        yaml.Items("fields", dataset.Fields, Field);
    }

    private static void Field(YamlText yaml, OssieField field)
    {
        yaml.Entry("name", field.Name)
            .Map("expression", expression => expression.Entry("sql", field.Expression));
        if (field.IsTime)
        {
            yaml.Map("dimension", dimension => dimension.Flag("is_time", true));
        }

        yaml.Entry("display_name", field.DisplayName).Entry("datatype", field.Datatype);
    }

    private static void Relationship(YamlText yaml, OssieRelationship relationship) => yaml
        .Entry("name", relationship.Name)
        .Entry("from", relationship.From)
        .Entry("to", relationship.To)
        .Texts("from_columns", relationship.FromColumns)
        .Texts("to_columns", relationship.ToColumns)
        .Entry("cardinality", "ManyToOne")
        .Map("ai_context", context => context.Entry("instructions", relationship.Instructions));

    private static void Metric(YamlText yaml, OssieMetric metric) => yaml
        .Entry("name", metric.Name)
        .Map("expression", expression => expression.Entry("sql", metric.Sql))
        .Entry("display_name", metric.DisplayName)
        .Entry("description", metric.Description)
        .Entry("datatype", "Float")
        .Items("nonportable_extensions", Extensions(metric), (extensions, extension) => extensions
            .Entry("vendor_name", extension.Vendor)
            .Map("data", extension.Data));

    /// <summary>What Ossie cannot say: the join path NVIDIA's importer asks for, and the grain and format certified here.</summary>
    private static List<(string Vendor, Action<YamlText> Data)> Extensions(OssieMetric metric)
    {
        var extensions = new List<(string Vendor, Action<YamlText> Data)>();
        if (metric.JoinPath.Count > 0)
        {
            extensions.Add(("NVIDIA_AUTO_ONTOLOGY", data => data.Texts("table_refs", metric.JoinPath)));
        }

        extensions.Add(("TABLES_TO_MEANING", data => data.Entry("grain", metric.Grain).Entry("format", metric.Format.ToString())));
        return extensions;
    }
}
