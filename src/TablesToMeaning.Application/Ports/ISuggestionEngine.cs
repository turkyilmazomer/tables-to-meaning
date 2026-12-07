using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Schema;

namespace TablesToMeaning.Application.Ports;

/// <summary>Proposes answers for guided items (deterministic rules in M2; merged with LLM suggestions in M3).</summary>
public interface ISuggestionEngine
{
    /// <summary>Proposes an answer for one item.</summary>
    /// <param name="stepKind">The step.</param>
    /// <param name="item">The item.</param>
    /// <param name="schema">The schema.</param>
    /// <param name="state">The guided state (earlier decisions).</param>
    /// <returns>The suggestion.</returns>
    Suggestion Suggest(GuidedStepKind stepKind, GuidedItem item, SchemaModel schema, GuidedSessionState state);
}
