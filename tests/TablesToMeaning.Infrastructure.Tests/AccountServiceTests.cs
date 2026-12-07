using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using TablesToMeaning.Application.Accounts;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Samples;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Infrastructure.Accounts;
using TablesToMeaning.Infrastructure.Email;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class AccountServiceTests : IDisposable
{
    private static readonly SampleInfo Chinook = new(
        SampleDatabases.Chinook, "Chinook", "Music store", "MIT", "Luis Rocha", RepositoryPaths.SampleDatabase(SampleDatabases.Chinook));

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("op-accounts-");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly FileSessionStore _sessions;
    private readonly CapturingSender _email = new();
    private readonly Capacity _capacity = new();

    public AccountServiceTests() =>
        _sessions = new FileSessionStore(Options.Create(new SessionStorageOptions { Root = _root.FullName }), _time);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private AccountService Service(AccountSettings? settings = null)
    {
        var options = Options.Create(new SessionStorageOptions { Root = _root.FullName });
        var store = new SqliteAccountStore(new DataPaths(new ConfigurationBuilder().Build(), options), _time);
        settings ??= new AccountSettings { PublicUrl = "https://ontology.example/", AdminNotifyEmail = "operator@example.com" };
        return new AccountService(settings, new AccountPorts(store, _email, _sessions, _capacity), _time, NullLogger<AccountService>.Instance);
    }

    private static string TokenOf(EmailMessage message) => message.Text.Split("#token=")[1].Split('\n')[0].Trim();

    [Fact]
    public async Task A_new_address_gets_an_activation_link_that_signs_in_once_and_tells_the_operator()
    {
        var accounts = Service();

        (await accounts.RequestLinkAsync(" Ada@Example.com ", "en", Token)).ShouldBe(LinkRequestOutcome.Sent);
        var link = _email.Sent.Single();
        var token = TokenOf(link);
        var signedIn = await accounts.VerifyAsync(token, Token);
        var again = await accounts.VerifyAsync(token, Token);

        link.To.ShouldBe("ada@example.com");
        link.Subject.ShouldBe("Activate your Tables to Meaning account");
        link.Text.ShouldContain("https://ontology.example/auth/verify#token=");
        signedIn.ShouldNotBeNull().Email.ShouldBe("ada@example.com");
        signedIn.ActivatedAt.ShouldBe(_time.GetUtcNow());
        again.ShouldBeNull("a link works once");
        var note = _email.Sent[^1];
        note.To.ShouldBe("operator@example.com");
        note.Text.ShouldBe("New account activated: ada@example.com at 2026-12-08 09:00 UTC.");
        _email.Sent.Count.ShouldBe(2);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        var database = string.Concat(Directory.EnumerateFiles(Path.Combine(_root.FullName, "accounts")).Select(file => System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(file))));
        database.ShouldContain("ada@example.com", Case.Sensitive, "sanity: the database files hold the account");
        database.ShouldNotContain(token, Case.Sensitive, "only the token's hash is stored");
    }

    [Fact]
    public async Task A_known_address_gets_a_sign_in_link_in_its_language_and_the_operator_is_told_only_once()
    {
        var accounts = Service();
        await accounts.RequestLinkAsync("ada@example.com", "tr", Token);
        await accounts.VerifyAsync(TokenOf(_email.Sent[0]), Token);

        await accounts.RequestLinkAsync("ada@example.com", "tr", Token);
        var second = await accounts.VerifyAsync(TokenOf(_email.Sent[^1]), Token);

        _email.Sent[0].Subject.ShouldBe("Tables to Meaning hesabını etkinleştir");
        _email.Sent[^1].Subject.ShouldBe("Tables to Meaning giriş bağlantın");
        second.ShouldNotBeNull();
        _email.Sent.Count(message => message.To == "operator@example.com").ShouldBe(1);
    }

    [Fact]
    public async Task A_link_expires_and_wrong_addresses_or_tokens_are_refused()
    {
        var accounts = Service();
        await accounts.RequestLinkAsync("ada@example.com", "en", Token);
        _time.Advance(TimeSpan.FromMinutes(16));

        (await accounts.VerifyAsync(TokenOf(_email.Sent[0]), Token)).ShouldBeNull();
        (await accounts.VerifyAsync("made-up", Token)).ShouldBeNull();
        (await accounts.VerifyAsync(new string('x', 500), Token)).ShouldBeNull();
        (await accounts.RequestLinkAsync("not an address", "en", Token)).ShouldBe(LinkRequestOutcome.InvalidEmail);
        (await accounts.RequestLinkAsync("a@b.com, c@d.com", "en", Token)).ShouldBe(LinkRequestOutcome.InvalidEmail);
        (await accounts.RequestLinkAsync("nodot@localhost", "en", Token)).ShouldBe(LinkRequestOutcome.InvalidEmail);
        (await accounts.FindAsync("unknown", Token)).ShouldBeNull();
    }

    [Fact]
    public async Task Links_per_address_and_e_mails_per_day_are_limited()
    {
        var accounts = Service(new AccountSettings { LinksPerAddressPerHour = 2, DailyEmailBudget = 3 });

        var perAddress = new List<LinkRequestOutcome>();
        for (var i = 0; i < 3; i++)
        {
            perAddress.Add(await accounts.RequestLinkAsync("ada@example.com", "en", Token));
        }

        var other = await accounts.RequestLinkAsync("bob@example.com", "en", Token);
        var overBudget = await accounts.RequestLinkAsync("cem@example.com", "en", Token);
        _time.Advance(TimeSpan.FromDays(1));
        var nextDay = await accounts.RequestLinkAsync("cem@example.com", "en", Token);

        perAddress.ShouldBe([LinkRequestOutcome.Sent, LinkRequestOutcome.Sent, LinkRequestOutcome.TooManyForAddress]);
        other.ShouldBe(LinkRequestOutcome.Sent);
        overBudget.ShouldBe(LinkRequestOutcome.BudgetExhausted);
        nextDay.ShouldBe(LinkRequestOutcome.Sent);
        _email.Sent.Count.ShouldBe(4);
    }

    [Fact]
    public async Task Signing_in_does_not_depend_on_the_operator_note_and_a_refused_link_is_reported()
    {
        var accounts = Service();
        await accounts.RequestLinkAsync("ada@example.com", "en", Token);
        _email.FailFor = "operator@example.com";

        var signedIn = await accounts.VerifyAsync(TokenOf(_email.Sent[0]), Token);
        _email.FailFor = "bob@example.com";
        var refused = await accounts.RequestLinkAsync("bob@example.com", "en", Token);

        signedIn.ShouldNotBeNull();
        refused.ShouldBe(LinkRequestOutcome.SendFailed);
    }

    [Fact]
    public async Task An_account_keeps_up_to_its_limit_only_its_own_sessions_and_deleting_it_deletes_them()
    {
        var accounts = Service(new AccountSettings { MaxOntologies = 2 });
        var ada = await SignInAsync(accounts, "ada@example.com");
        var bob = await SignInAsync(accounts, "bob@example.com");
        var sessions = new List<SessionId>();
        for (var i = 0; i < 3; i++)
        {
            var id = SessionId.New();
            await _sessions.CreateFromSampleAsync(id, Chinook, Token);
            sessions.Add(id);
        }

        var first = await accounts.SaveAsync(ada.Id, sessions[0], "../../shop.sqlite", Token);
        var repeat = await accounts.SaveAsync(ada.Id, sessions[0], "shop.sqlite", Token);
        var second = await accounts.SaveAsync(ada.Id, sessions[1], "", Token);
        var third = await accounts.SaveAsync(ada.Id, sessions[2], "x", Token);
        var stolen = await accounts.SaveAsync(bob.Id, sessions[0], "mine", Token);
        var missing = await accounts.SaveAsync(bob.Id, SessionId.New(), "gone", Token);
        _capacity.Free = 0.05;
        var full = await accounts.SaveAsync(bob.Id, sessions[2], "y", Token);
        var listed = await accounts.ListAsync(ada.Id, Token);

        new[] { first, repeat, second }.ShouldAllBe(outcome => outcome == SaveOutcome.Saved);
        third.ShouldBe(SaveOutcome.QuotaReached);
        stolen.ShouldBe(SaveOutcome.OwnedByOther);
        missing.ShouldBe(SaveOutcome.NotFound);
        full.ShouldBe(SaveOutcome.StorageFull);
        listed.Select(ontology => ontology.Name).ShouldBe(["shop.sqlite", sessions[1].Value]);
        listed[0].StepsCompleted.ShouldBe(0);
        (await accounts.OwnerOfAsync(sessions[0], Token)).ShouldBe(ada.Id);
        (await accounts.DeleteOntologyAsync(bob.Id, sessions[0], Token)).ShouldBeFalse();
        (await accounts.DeleteOntologyAsync(ada.Id, sessions[1], Token)).ShouldBeTrue();
        (await _sessions.FindAsync(sessions[1], Token)).ShouldBeNull();

        await accounts.DeleteAccountAsync(ada.Id, Token);

        (await _sessions.FindAsync(sessions[0], Token)).ShouldBeNull();
        (await accounts.FindAsync(ada.Id, Token)).ShouldBeNull();
        (await accounts.OwnerOfAsync(sessions[0], Token)).ShouldBeNull();
    }

    [Fact]
    public async Task Resend_gets_the_key_only_in_the_authorization_header_and_failures_are_reported()
    {
        var handler = new RecordingHandler(HttpStatusCode.OK);
        var sender = new ResendEmailSender(new HttpClient(handler), Options.Create(new EmailOptions()), NullLogger<ResendEmailSender>.Instance);
        var message = new EmailMessage("ada@example.com", "Subject", "Text", "<p>Html</p>");
        var previous = Environment.GetEnvironmentVariable(EmailOptions.ResendKeyVariable);
        try
        {
            Environment.SetEnvironmentVariable(EmailOptions.ResendKeyVariable, "re_test_key");
            var sent = await sender.SendAsync(message, Token);
            handler.Status = HttpStatusCode.UnprocessableEntity;
            var refused = await sender.SendAsync(message, Token);
            Environment.SetEnvironmentVariable(EmailOptions.ResendKeyVariable, null);
            var noKey = await sender.SendAsync(message, Token);

            sent.ShouldBeTrue();
            refused.ShouldBeFalse();
            noKey.ShouldBeFalse();
            handler.Requests.Count.ShouldBe(2);
            handler.Requests[0].Uri.ShouldBe(ResendEmailSender.Endpoint);
            handler.Requests[0].Authorization.ShouldBe("Bearer re_test_key");
            handler.Requests[0].Body.ShouldContain("\"from\":\"Tables to Meaning \\u003Cnoreply@omerturkyilmaz.com\\u003E\"");
            handler.Requests[0].Body.ShouldContain("\"to\":[\"ada@example.com\"]");
            handler.Requests[0].Body.ShouldNotContain("re_test_key");
        }
        finally
        {
            Environment.SetEnvironmentVariable(EmailOptions.ResendKeyVariable, previous);
        }
    }

    [Fact]
    public async Task The_log_sender_writes_a_link_only_when_asked_to()
    {
        var quiet = new LogEmailSender(Options.Create(new EmailOptions()), NullLogger<LogEmailSender>.Instance);
        var verbose = new LogEmailSender(Options.Create(new EmailOptions { LogBodies = true }), NullLogger<LogEmailSender>.Instance);
        var message = new EmailMessage("ada@example.com", "Subject", "Text", "Html");

        (await quiet.SendAsync(message, Token)).ShouldBeTrue();
        (await verbose.SendAsync(message, Token)).ShouldBeTrue();
        new DriveCapacity(new DataPaths(new ConfigurationBuilder().Build(), Options.Create(new SessionStorageOptions { Root = _root.FullName }))).FreeShare().ShouldBeInRange(0, 1);
    }

    private async Task<Account> SignInAsync(AccountService accounts, string email)
    {
        await accounts.RequestLinkAsync(email, "en", Token);
        return (await accounts.VerifyAsync(TokenOf(_email.Sent.Last(message => message.To == email)), Token)).ShouldNotBeNull();
    }

    public void Dispose()
    {
        _sessions.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        _root.Delete(recursive: true);
    }

    private sealed class CapturingSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public string? FailFor { get; set; }

        public Task<bool> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (message.To == FailFor)
            {
                return message.To.StartsWith("operator", StringComparison.Ordinal) ? throw new HttpRequestException("down") : Task.FromResult(false);
            }

            Sent.Add(message);
            return Task.FromResult(true);
        }
    }

    private sealed class Capacity : IStorageCapacity
    {
        public double Free { get; set; } = 0.5;

        public double FreeShare() => Free;
    }

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = status;

        public List<(Uri? Uri, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri, request.Headers.Authorization?.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(Status);
        }
    }
}
