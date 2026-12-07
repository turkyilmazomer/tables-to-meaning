using System.Runtime.CompilerServices;

namespace TablesToMeaning.Api.IntegrationTests;

public static class ModuleInitializer
{
    /// <summary>Stores Verify snapshots in Snapshots/ next to the project (committed; *.received.* files are ignored).</summary>
    [ModuleInitializer]
    public static void Initialize() =>
        Verifier.DerivePathInfo((_, projectDirectory, type, method) =>
            new PathInfo(Path.Combine(projectDirectory, "Snapshots"), type.Name, method.Name));
}
