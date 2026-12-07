namespace TablesToMeaning.Infrastructure.Semantics;

/// <summary>
/// Marker type used to locate the Infrastructure.Semantics assembly (for example in architecture tests).
/// </summary>
public static class SemanticsAssembly
{
    /// <summary>Gets the Infrastructure.Semantics assembly.</summary>
    public static System.Reflection.Assembly Assembly => typeof(SemanticsAssembly).Assembly;
}
