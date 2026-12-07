namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>
/// Refuses to create a real model client in CI. CI never sets <see cref="OptInVariable"/>, so a test or a
/// misconfiguration cannot reach a paid provider there.
/// </summary>
public static class RealLlmGuard
{
    /// <summary>Environment variable that allows real calls when CI is set (never set in CI).</summary>
    public const string OptInVariable = "OP_ALLOW_REAL_LLM";

    /// <summary>Throws when running in CI without the explicit opt-in.</summary>
    /// <param name="environment">Reads environment variables (injectable for tests).</param>
    public static void EnsureAllowed(Func<string, string?>? environment = null)
    {
        var read = environment ?? Environment.GetEnvironmentVariable;
        var inCi = string.Equals(read("CI"), "true", StringComparison.OrdinalIgnoreCase);
        if (inCi && !string.Equals(read(OptInVariable), "1", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Real LLM calls are disabled in CI. Set {OptInVariable}=1 only outside CI.");
        }
    }
}
