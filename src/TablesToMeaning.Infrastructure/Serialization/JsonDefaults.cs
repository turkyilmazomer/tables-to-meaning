using System.Text.Json;
using System.Text.Json.Serialization;

namespace TablesToMeaning.Infrastructure.Serialization;

/// <summary>JSON settings for session files: camelCase, enums as strings.</summary>
internal static class JsonDefaults
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };
}
