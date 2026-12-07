using System.Reflection;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class InfrastructureDependencyTests
{
    private const string ApiAssemblyName = "TablesToMeaning.Api";
    private static readonly string[] AllowedProjects = ["TablesToMeaning.Application", "TablesToMeaning.Domain"];

    public static TheoryData<string> InfrastructureAssemblies => new()
    {
        InfrastructureAssembly.Assembly.GetName().Name!,
        SemanticsAssembly.Assembly.GetName().Name!,
    };

    [Theory]
    [MemberData(nameof(InfrastructureAssemblies))]
    public void Infrastructure_assembly_does_not_reference_the_Api(string assemblyName) =>
        ArchitectureAssertions.NonFrameworkReferences(Assembly.Load(assemblyName))
            .ShouldNotContain(ApiAssemblyName);

    [Theory]
    [MemberData(nameof(InfrastructureAssemblies))]
    public void Infrastructure_project_references_only_Application_and_Domain(string assemblyName) =>
        ArchitectureAssertions.DeclaredProjectReferences($"src/{assemblyName}/{assemblyName}.csproj")
            .ShouldBe(AllowedProjects);
}
