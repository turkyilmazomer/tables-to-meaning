using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Application.Tests;

public sealed class ApplicationDependencyTests
{
    private const string ApplicationProject = "src/TablesToMeaning.Application/TablesToMeaning.Application.csproj";
    private static readonly string[] AllowedProjects = ["TablesToMeaning.Domain"];

    /// <summary>Only abstraction packages: Application must never depend on SQLite, RDF, ASP.NET or other infrastructure.</summary>
    private static readonly string[] AllowedPackages =
    [
        "Microsoft.Extensions.DependencyInjection.Abstractions",
        "Microsoft.Extensions.Logging.Abstractions",
    ];

    [Fact]
    public void Application_assembly_references_only_Domain_abstractions_and_the_base_class_library() =>
        ArchitectureAssertions.NonFrameworkReferences(ApplicationAssembly.Assembly)
            .ShouldAllBe(name => AllowedProjects.Contains(name) || AllowedPackages.Contains(name));

    [Fact]
    public void Application_project_references_only_Domain() =>
        ArchitectureAssertions.DeclaredProjectReferences(ApplicationProject).ShouldBe(AllowedProjects);

    [Fact]
    public void Application_project_declares_only_abstraction_packages() =>
        ArchitectureAssertions.DeclaredPackageReferences(ApplicationProject).ShouldBe(AllowedPackages);
}
