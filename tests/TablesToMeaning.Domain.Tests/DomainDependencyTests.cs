using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Domain.Tests;

public sealed class DomainDependencyTests
{
    private const string DomainProject = "src/TablesToMeaning.Domain/TablesToMeaning.Domain.csproj";

    [Fact]
    public void Domain_assembly_references_only_the_base_class_library() =>
        ArchitectureAssertions.NonFrameworkReferences(DomainAssembly.Assembly).ShouldBeEmpty();

    [Fact]
    public void Domain_project_declares_no_project_references() =>
        ArchitectureAssertions.DeclaredProjectReferences(DomainProject).ShouldBeEmpty();

    [Fact]
    public void Domain_project_declares_no_package_references() =>
        ArchitectureAssertions.DeclaredPackageReferences(DomainProject).ShouldBeEmpty();
}
