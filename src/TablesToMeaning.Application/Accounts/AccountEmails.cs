using System.Globalization;
using System.Net;

namespace TablesToMeaning.Application.Accounts;

/// <summary>The e-mails accounts send, in English or Turkish: the sign-in link and the note to the operator.</summary>
public static class AccountEmails
{
    /// <summary>The e-mail with a sign-in link.</summary>
    /// <param name="to">Recipient.</param>
    /// <param name="link">The link.</param>
    /// <param name="firstTime">The account is not activated yet.</param>
    /// <param name="locale"><c>tr</c> or anything else for English.</param>
    /// <param name="minutes">How long the link works.</param>
    /// <returns>The e-mail.</returns>
    public static EmailMessage SignIn(string to, string link, bool firstTime, string? locale, int minutes)
    {
        var turkish = string.Equals(locale, "tr", StringComparison.OrdinalIgnoreCase);
        var minutesText = minutes.ToString(CultureInfo.InvariantCulture);
        var (subject, intro, action, note) = (turkish, firstTime) switch
        {
            (true, true) => ("Tables to Meaning hesabını etkinleştir", "Hesabını etkinleştirmek ve giriş yapmak için bu bağlantıyı aç:", "Hesabımı etkinleştir", $"Bağlantı {minutesText} dakika geçerli ve tek kullanımlık. Bu isteği sen yapmadıysan bu e-postayı yok sayabilirsin."),
            (true, false) => ("Tables to Meaning giriş bağlantın", "Giriş yapmak için bu bağlantıyı aç:", "Giriş yap", $"Bağlantı {minutesText} dakika geçerli ve tek kullanımlık. Bu isteği sen yapmadıysan bu e-postayı yok sayabilirsin."),
            (false, true) => ("Activate your Tables to Meaning account", "Open this link to activate your account and sign in:", "Activate my account", $"The link works for {minutesText} minutes and only once. If you did not ask for it, you can ignore this e-mail."),
            _ => ("Your Tables to Meaning sign-in link", "Open this link to sign in:", "Sign in", $"The link works for {minutesText} minutes and only once. If you did not ask for it, you can ignore this e-mail."),
        };
        var text = $"{intro}\n\n{link}\n\n{note}\n";
        var html = $"""<p>{WebUtility.HtmlEncode(intro)}</p><p><a href="{WebUtility.HtmlEncode(link)}" style="display:inline-block;padding:10px 18px;border-radius:999px;background:#3b6fd8;color:#ffffff;text-decoration:none;font-weight:600">{WebUtility.HtmlEncode(action)}</a></p><p style="color:#5e6b7a">{WebUtility.HtmlEncode(note)}</p>""";
        return new EmailMessage(to, subject, text, html);
    }

    /// <summary>The note to the operator about an activated account: only the address and the time.</summary>
    /// <param name="to">The operator's address.</param>
    /// <param name="email">The activated address.</param>
    /// <param name="at">When.</param>
    /// <returns>The e-mail.</returns>
    public static EmailMessage Activated(string to, string email, DateTimeOffset at)
    {
        var when = at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var text = $"New account activated: {email} at {when}.";
        return new EmailMessage(to, "Tables to Meaning: new account", text, $"<p>{WebUtility.HtmlEncode(text)}</p>");
    }
}
