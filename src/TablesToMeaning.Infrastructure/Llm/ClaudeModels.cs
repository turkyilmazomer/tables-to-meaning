namespace TablesToMeaning.Infrastructure.Llm;

/// <summary>The Claude models offered for generation, with list prices (USD per million tokens) for estimates.</summary>
internal static class ClaudeModels
{
    /// <summary>Default for the Build path: within 5 points of Opus on the samples at half the price.</summary>
    public const string Sonnet = "claude-sonnet-5-5";

    /// <summary>Offered as an option; used for the bundled precomputed suggestions.</summary>
    public const string Opus = "claude-opus-5-5";

    private const decimal SonnetInput = 2m;
    private const decimal SonnetOutput = 10m;
    private const decimal OpusInput = 4m;
    private const decimal OpusOutput = 20m;

    /// <summary>Known models, in the order they are offered.</summary>
    public static IReadOnlyList<(string Model, decimal Input, decimal Output)> Known { get; } =
    [
        (Sonnet, SonnetInput, SonnetOutput),
        (Opus, OpusInput, OpusOutput),
    ];

    /// <summary>The list price of a known model, or null.</summary>
    /// <param name="model">The model id.</param>
    /// <returns>Input and output price per million tokens.</returns>
    public static (decimal Input, decimal Output)? Price(string model) =>
        Known.Where(known => known.Model == model).Select(known => ((decimal, decimal)?)(known.Input, known.Output)).FirstOrDefault();
}
