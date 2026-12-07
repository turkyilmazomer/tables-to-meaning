using TablesToMeaning.Application.Samples;

namespace TablesToMeaning.Application.Ports;

/// <summary>The bundled sample databases.</summary>
public interface ISampleCatalog
{
    /// <summary>Lists the samples ordered by identifier.</summary>
    /// <returns>The samples.</returns>
    IReadOnlyList<SampleInfo> List();

    /// <summary>Finds a sample by identifier (ordinal, case-sensitive).</summary>
    /// <param name="sampleId">The identifier.</param>
    /// <returns>The sample, or <see langword="null"/>.</returns>
    SampleInfo? Find(string sampleId);
}
