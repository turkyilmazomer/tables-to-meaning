using TablesToMeaning.Application.Samples;

namespace TablesToMeaning.Api.Contracts;

/// <summary>A sample database offered in the Explore path.</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Title">Display title.</param>
/// <param name="Description">Short description.</param>
/// <param name="License">License identifier.</param>
/// <param name="Attribution">Attribution text.</param>
/// <param name="Synthetic">Generated data (show the synthetic banner).</param>
public sealed record SampleDto(string Id, string Title, string Description, string License, string Attribution, bool Synthetic)
{
    /// <summary>Maps a sample.</summary>
    /// <param name="sample">The sample.</param>
    /// <returns>The DTO.</returns>
    public static SampleDto From(SampleInfo sample) =>
        new(sample.Id, sample.Title, sample.Description, sample.License, sample.Attribution, sample.Synthetic);
}
