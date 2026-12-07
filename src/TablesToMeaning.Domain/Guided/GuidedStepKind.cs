namespace TablesToMeaning.Domain.Guided;

/// <summary>The six steps of the guided flow, in order.</summary>
public enum GuidedStepKind
{
    /// <summary>Step 1: concept, link table or enumeration.</summary>
    ClassifyTables,

    /// <summary>Step 2: label, description and synonyms.</summary>
    NameConcepts,

    /// <summary>Step 3: relationship name, direction and characteristics.</summary>
    DefineRelationships,

    /// <summary>Step 4: certified metric definitions.</summary>
    DefineMetrics,

    /// <summary>Step 5: questions answered with and without the ontology.</summary>
    AskQuestions,

    /// <summary>Step 6: deliberately wrong definitions.</summary>
    BreakIt,
}
