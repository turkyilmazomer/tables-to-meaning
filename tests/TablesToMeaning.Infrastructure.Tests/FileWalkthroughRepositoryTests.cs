using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

public sealed class FileWalkthroughRepositoryTests
{
    private readonly FileWalkthroughRepository _repository;

    public FileWalkthroughRepositoryTests()
    {
        var options = Options.Create(new SampleOptions { Path = RepositoryPaths.Samples });
        var catalog = new FileSampleCatalog(options, NullLogger<FileSampleCatalog>.Instance);
        _repository = new FileWalkthroughRepository(catalog, options, NullLogger<FileWalkthroughRepository>.Instance);
    }

    [Theory]
    [InlineData("aero", 10, 9, 13, 3)]
    [InlineData("chinook", 11, 10, 10, 3)]
    [InlineData("northwind", 13, 11, 11, 3)]
    public void Loads_every_walkthrough_with_an_intro_per_step(string sampleId, int classify, int name, int relationships, int metrics)
    {
        var walkthrough = _repository.Find(sampleId).ShouldNotBeNull();

        walkthrough.Steps.Select(step => step.Items.Count).ShouldBe([classify, name, relationships, metrics]);
        walkthrough.Steps.ShouldAllBe(step => step.Intro.Length > 0 && step.Items.All(item => item.Explanation.Length > 0));
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Following_the_walkthrough_meets_exactly_its_items_and_satisfies_every_assumption(string sampleId)
    {
        var walkthrough = _repository.Find(sampleId).ShouldNotBeNull();
        var schema = await WalkthroughSchemas.ReadAsync(sampleId, TestContext.Current.CancellationToken);

        var state = GuidedPaths.FollowWalkthrough(schema, walkthrough);

        foreach (var step in walkthrough.Steps)
        {
            GuidedItemCatalog.ItemsFor(step.Step, schema, state).Select(item => item.TargetId)
                .ShouldBe(step.Items.Select(item => item.TargetId), ignoreOrder: true, customMessage: step.Step.ToString());
            step.Items.SelectMany(item => item.DependsOn).ShouldAllBe(assumption => assumption.Violation(state) == null);
        }
    }

    [Fact]
    public void Parses_the_two_layer_reports_to_answer()
    {
        var expected = _repository.Find("chinook")!.Find(GuidedStepKind.DefineRelationships, "Employee.ReportsTo")!.Expected.Relationship!;

        expected.Name.ShouldBe("reportsTo");
        expected.Characteristics.ShouldBe([PropertyCharacteristic.Functional]);
        expected.InferChain.ShouldBeTrue();
    }

    [Fact]
    public void Parses_the_link_table_answer_with_its_inverse()
    {
        var expected = _repository.Find("aero")!.Find(GuidedStepKind.DefineRelationships, "CRW_ASG")!.Expected.Relationship!;

        expected.Name.ShouldBe("crewedBy");
        expected.Inverse.ShouldBe("worksOn");
        expected.Characteristics.ShouldBeEmpty();
    }

    [Fact]
    public void Returns_null_for_unknown_samples() => _repository.Find("adventureworks").ShouldBeNull();
}
