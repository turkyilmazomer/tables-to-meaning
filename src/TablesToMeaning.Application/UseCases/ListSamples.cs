using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Samples;

namespace TablesToMeaning.Application.UseCases;

/// <summary>Lists the bundled sample databases.</summary>
public sealed class ListSamples(ISampleCatalog catalog)
{
    /// <summary>Lists the samples.</summary>
    /// <returns>The samples ordered by identifier.</returns>
    public IReadOnlyList<SampleInfo> Execute() => catalog.List();
}
