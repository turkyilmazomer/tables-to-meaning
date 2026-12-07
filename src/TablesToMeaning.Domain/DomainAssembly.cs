namespace TablesToMeaning.Domain;

/// <summary>
/// Marker type used to locate the Domain assembly (for example in architecture tests).
/// </summary>
public static class DomainAssembly
{
    /// <summary>Gets the Domain assembly.</summary>
    public static System.Reflection.Assembly Assembly => typeof(DomainAssembly).Assembly;
}
