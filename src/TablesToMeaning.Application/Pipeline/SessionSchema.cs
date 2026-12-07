using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Pipeline;

/// <summary>A session's schema together with its column profiles.</summary>
/// <param name="Schema">Schema with declared and inferred foreign keys.</param>
/// <param name="Profiles">Column profiles per table.</param>
public sealed record SessionSchema(SchemaModel Schema, IReadOnlyList<TableProfile> Profiles);
