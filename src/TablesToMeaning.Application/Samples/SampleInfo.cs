namespace TablesToMeaning.Application.Samples;

/// <summary>A bundled sample database.</summary>
/// <param name="Id">Stable identifier, for example <c>chinook</c>.</param>
/// <param name="Title">Display title.</param>
/// <param name="Description">Short description.</param>
/// <param name="License">License identifier.</param>
/// <param name="Attribution">Attribution text.</param>
/// <param name="DatabasePath">Absolute path of the bundled SQLite file.</param>
/// <param name="Synthetic">The data is generated (the UI shows a "Synthetic data" banner).</param>
public sealed record SampleInfo(string Id, string Title, string Description, string License, string Attribution, string DatabasePath, bool Synthetic = false);
