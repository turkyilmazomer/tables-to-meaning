using TablesToMeaning.Domain.Guided;

namespace TablesToMeaning.Application.Ports;

/// <summary>Curated walkthroughs for the bundled samples.</summary>
public interface IWalkthroughRepository
{
    /// <summary>Finds the walkthrough of a sample.</summary>
    /// <param name="sampleId">The sample identifier.</param>
    /// <returns>The walkthrough, or <see langword="null"/> when the sample has none (for example uploaded databases).</returns>
    Walkthrough? Find(string sampleId);
}
