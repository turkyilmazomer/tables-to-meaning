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
}
