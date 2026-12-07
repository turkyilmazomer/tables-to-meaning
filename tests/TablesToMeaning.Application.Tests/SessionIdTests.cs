using TablesToMeaning.Application.Sessions;

namespace TablesToMeaning.Application.Tests;

public sealed class SessionIdTests
{
    [Fact]
    public void New_creates_22_character_base64url_identifiers_that_parse_back()
    {
        var sessionId = SessionId.New();

        sessionId.Value.Length.ShouldBe(22);
        SessionId.TryParse(sessionId.Value, out var parsed).ShouldBeTrue();
        parsed.ShouldBe(sessionId);
    }

    [Fact]
    public void New_creates_distinct_identifiers() =>
        Enumerable.Range(0, 1000).Select(_ => SessionId.New().Value).Distinct().Count().ShouldBe(1000);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("../../../../etc/passwd")]
    [InlineData("AAAAAAAAAA/AAAAAAAAAAA")]
    [InlineData("AAAAAAAAAA+AAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA=")]
    public void TryParse_rejects_malformed_identifiers(string? text) =>
        SessionId.TryParse(text, out _).ShouldBeFalse();
}
