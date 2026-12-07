namespace TablesToMeaning.Infrastructure.Email;

/// <summary>E-mail settings (section <c>Email</c>); the Resend key is read from <c>RESEND_API_KEY</c> and never logged.</summary>
public sealed class EmailOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Email";

    /// <summary>The environment variable with the Resend key.</summary>
    public const string ResendKeyVariable = "RESEND_API_KEY";

    /// <summary>Gets or sets the provider: <c>Log</c> (development and tests) or <c>Resend</c>.</summary>
    public string Provider { get; set; } = "Log";

    /// <summary>Gets or sets the sender address.</summary>
    public string From { get; set; } = "noreply@omerturkyilmaz.com";

    /// <summary>Gets or sets the sender name.</summary>
    public string FromName { get; set; } = "Tables to Meaning";

    /// <summary>Gets or sets a value indicating whether the log sender writes whole e-mails, sign-in links included (development only).</summary>
    public bool LogBodies { get; set; }
}
