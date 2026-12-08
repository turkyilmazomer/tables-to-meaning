namespace TablesToMeaning.Domain;

/// <summary>Where an ontology element or schema fact came from.</summary>
public enum ProvenanceKind
{
    /// <summary>Derived mechanically from the declared database schema.</summary>
    DirectMapping,

    /// <summary>Inferred by a deterministic heuristic (for example, a foreign key found by name and value coverage).</summary>
    Inferred,

    /// <summary>Suggested by a language model.</summary>
    LlmSuggested,

    /// <summary>Accepted by the user as suggested.</summary>
    UserAccepted,

    /// <summary>Edited by the user.</summary>
    UserEdited,

    /// <summary>Proposed by a deterministic rule and applied without user review (the user skipped the item).</summary>
    Suggested,

    /// <summary>Decided by the user's own AI assistant through the MCP build tools.</summary>
    AgentDecided,
}
