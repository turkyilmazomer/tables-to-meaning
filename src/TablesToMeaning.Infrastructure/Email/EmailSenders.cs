using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Ports;

namespace TablesToMeaning.Infrastructure.Email;

/// <summary>
/// Sends through Resend's HTTP API. The key comes from <c>RESEND_API_KEY</c> and is only ever put in the Authorization
/// header; failures are logged with the status code, never with the key or the message body.
/// </summary>
internal sealed partial class ResendEmailSender(HttpClient http, IOptions<EmailOptions> options, ILogger<ResendEmailSender> logger) : IEmailSender
{
    /// <summary>Resend's API endpoint for one e-mail.</summary>
    public static readonly Uri Endpoint = new("https://api.resend.com/emails");

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var key = Environment.GetEnvironmentVariable(EmailOptions.ResendKeyVariable);
        if (string.IsNullOrWhiteSpace(key))
        {
            LogNoKey();
            return false;
        }

        var settings = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(new { from = $"{settings.FromName} <{settings.From}>", to = new[] { message.To }, subject = message.Subject, html = message.Html, text = message.Text }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            LogRefused((int)response.StatusCode);
            return false;
        }
        catch (HttpRequestException exception)
        {
            LogUnreachable(exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "E-mail is set to Resend but RESEND_API_KEY is not set; nothing was sent.")]
    private partial void LogNoKey();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend refused an e-mail (status {Status}).")]
    private partial void LogRefused(int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Resend could not be reached.")]
    private partial void LogUnreachable(Exception exception);
}

/// <summary>
/// Development and tests: nothing is sent. With <c>Email:LogBodies</c> the whole e-mail is logged so a developer can use
/// the link; otherwise only that an e-mail was not sent, so a missing provider in production never leaks a link.
/// </summary>
internal sealed partial class LogEmailSender(IOptions<EmailOptions> options, ILogger<LogEmailSender> logger) : IEmailSender
{
    public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (options.Value.LogBodies)
        {
            LogBody(message.Subject, message.Text);
        }
        else
        {
            LogNotSent();
        }

        return Task.FromResult(true);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail (not sent, development): {Subject}\n{Text}")]
    private partial void LogBody(string subject, string text);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No e-mail provider is configured (Email:Provider); an e-mail was not sent.")]
    private partial void LogNotSent();
}

/// <summary>The free share of the file system that holds the saved data (on Linux the volume mounted there, not the container's root).</summary>
internal sealed class DriveCapacity(Accounts.DataPaths paths) : IStorageCapacity
{
    public double FreeShare()
    {
        try
        {
            Directory.CreateDirectory(paths.Root);
            var drive = new DriveInfo(paths.Root);
            return drive.TotalSize == 0 ? 1 : (double)drive.AvailableFreeSpace / drive.TotalSize;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return 1;
        }
    }
}
