namespace TablesToMeaning.Infrastructure.Samples;

/// <summary>Where the bundled samples live.</summary>
public sealed class SampleOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Samples";

    /// <summary>Gets or sets the absolute path of the <c>samples</c> folder.</summary>
    public string Path { get; set; } = string.Empty;
}
