namespace TablesToMeaning.Application.Guided;

/// <summary>Who records a decision: the user in the app, or the user's AI assistant through the MCP build tools.</summary>
public enum DecisionActor
{
    /// <summary>The user, in the app.</summary>
    User,

    /// <summary>The user's AI assistant, with a connection code that allows building.</summary>
    Assistant,
}
