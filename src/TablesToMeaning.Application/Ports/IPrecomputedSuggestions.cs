using TablesToMeaning.Domain.Suggestions;

namespace TablesToMeaning.Application.Ports;

/// <summary>AI suggestions produced ahead of time for the bundled samples, so the Explore path needs no model call.</summary>
public interface IPrecomputedSuggestions
{
    /// <summary>Finds fresh precomputed suggestions (same database checksum and prompt version).</summary>
    /// <param name="sampleId">The sample.</param>
    /// <param name="policy">What was sent to the model.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The suggestions, or <see langword="null"/> when none exist or they are stale.</returns>
    Task<LlmSuggestionSet?> FindAsync(string sampleId, LlmDataPolicy policy, CancellationToken cancellationToken);
}
