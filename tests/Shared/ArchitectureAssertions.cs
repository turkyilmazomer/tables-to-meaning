using System.Reflection;
using System.Xml.Linq;

namespace TablesToMeaning.Tests.Shared;

/// <summary>
/// Helpers that enforce the Clean Architecture dependency direction, both on compiled
/// assemblies and on the declared references in the .csproj files.
/// </summary>
internal static class ArchitectureAssertions
{
    private static readonly string[] FrameworkPrefixes = ["System", "Microsoft.Win32", "netstandard", "mscorlib"];

    /// <summary>Referenced assembly names, excluding the .NET base class library.</summary>
    public static IReadOnlyList<string> NonFrameworkReferences(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .Where(name => !FrameworkPrefixes.Any(prefix => IsSameOrChild(name, prefix)))
            .Order(StringComparer.Ordinal)];

    /// <summary>File names (without extension) of the projects a project declares as references.</summary>
    public static IReadOnlyList<string> DeclaredProjectReferences(string projectRelativePath) =>
        [.. LoadProject(projectRelativePath)
            .Descendants("ProjectReference")
            .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
            .Select(include => Path.GetFileNameWithoutExtension(include.Replace('\\', '/')))
            .Order(StringComparer.Ordinal)];

    /// <summary>Package ids a project declares directly in its .csproj.</summary>
    public static IReadOnlyList<string> DeclaredPackageReferences(string projectRelativePath) =>
        [.. LoadProject(projectRelativePath)
            .Descendants("PackageReference")
            .Select(element => (string?)element.Attribute("Include") ?? string.Empty)
            .Order(StringComparer.Ordinal)];

    private static XDocument LoadProject(string projectRelativePath) =>
        XDocument.Load(Path.Combine(RepositoryPaths.Root, projectRelativePath));

    private static bool IsSameOrChild(string name, string prefix) =>
        name.Equals(prefix, StringComparison.Ordinal) || name.StartsWith(prefix + ".", StringComparison.Ordinal);
}
