namespace TablesToMeaning.Application.Ingest;

/// <summary>
/// Raised when a database fails an ingest check. The message is safe to show to the user.
/// </summary>
public sealed class DatabaseRejectedException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseRejectedException"/> class.</summary>
    public DatabaseRejectedException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseRejectedException"/> class.</summary>
    /// <param name="message">User-safe reason.</param>
    public DatabaseRejectedException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseRejectedException"/> class.</summary>
    /// <param name="message">User-safe reason.</param>
    /// <param name="innerException">The underlying error.</param>
    public DatabaseRejectedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseRejectedException"/> class.</summary>
    /// <param name="error">The reason as a code and parameters; its English text is the message.</param>
    /// <param name="innerException">The underlying error, if any.</param>
    public DatabaseRejectedException(Errors.UserError error, Exception? innerException = null)
        : base(error.Text, innerException)
    {
        Error = error;
    }

    /// <summary>Gets the reason as a code and parameters, for the UI.</summary>
    public Errors.UserError? Error { get; }
}
