using TablesToMeaning.Domain.Schema;
using TablesToMeaning.Tests.Shared;

[assembly: AssemblyFixture(typeof(TestTimeoutsFixture))]

namespace TablesToMeaning.Tests.Shared;

/// <summary>Timeouts that guard production against pathological input, raised so a loaded test machine does not trip them.</summary>
internal static class TestTimeouts
{
    /// <summary>Generous: the tests check what a pattern matches, not how fast (production keeps 100 ms).</summary>
    public static readonly TimeSpan PatternMatch = TimeSpan.FromSeconds(10);
}

/// <summary>
/// Applies <see cref="TestTimeouts"/> before the assembly's first test. An assembly fixture, not a module initializer:
/// touching the Domain while the test assembly loads would load it before coverage instruments it, and its lines would
/// not be counted.
/// </summary>
internal sealed class TestTimeoutsFixture
{
    /// <summary>Applies the test timeouts.</summary>
    public TestTimeoutsFixture() => ValuePatternClassifier.MatchTimeout = TestTimeouts.PatternMatch;
}
