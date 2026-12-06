using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OntologyPlayground.Application.Querying;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Infrastructure.Samples;
using OntologyPlayground.Infrastructure.Serialization;
using OntologyPlayground.Infrastructure.Tests.Fixtures;
using OntologyPlayground.Tests.Shared;

namespace OntologyPlayground.Infrastructure.Tests;

/// <summary>The ready-made questions of every sample: their gold queries run through the guard, and their scenarios apply.</summary>
public sealed class QuestionCatalogTests
{
    private const int MinQuestions = 5;
    private const int MaxQuestions = 8;
    private const int MinSecondRound = 2;
    private const int MaxSecondRound = 3;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public void Every_sample_has_five_to_eight_first_round_questions_two_or_three_predicted_ones_and_one_to_refuse(string sampleId)
    {
        var questions = QueryWorlds.Questions(sampleId);

        var answer = questions.Questions.Where(question => question.Expect == QuestionExpectation.Answer).ToList();
        answer.Count(question => question.Round == 1).ShouldBeInRange(MinQuestions, MaxQuestions);
        var second = answer.Where(question => question.Round == 2).ToList();
        second.Count.ShouldBeInRange(MinSecondRound, MaxSecondRound);
        second.ShouldAllBe(question => question.Prediction != null && !string.IsNullOrWhiteSpace(question.PredictionReason));
        answer.Where(question => question.Round == 1).ShouldAllBe(question => question.Prediction == null);
        answer.ShouldAllBe(question => !string.IsNullOrWhiteSpace(question.GoldSql));
        questions.Questions.Count(question => question.Expect == QuestionExpectation.Refuse).ShouldBe(1);
        questions.Questions.Select(question => question.Id).ShouldBeUnique();
        questions.Scenarios.Count.ShouldBe(2);
        questions.Scenarios.SelectMany(scenario => scenario.QuestionIds).ShouldAllBe(id => questions.Find(id) != null);
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Gold_queries_run_through_the_guard(string sampleId)
    {
        var world = await QueryWorlds.GetAsync(sampleId);
        var text = new StringBuilder();
        foreach (var question in QueryWorlds.Questions(sampleId).Questions.Where(question => question.GoldSql is not null))
        {
            var (_, _, rows, problem) = await QueryWorlds.Answering().RunAsync(world, question.GoldSql!, Token);
            problem.ShouldBeNull($"{question.Id}: {problem}");
            text.Append(CultureInfo.InvariantCulture, $"{question.Id}. {question.Question}\n");
            foreach (var row in rows!.Rows)
            {
                text.Append("  ").AppendJoin(" | ", row.Select(value => Convert.ToString(value, CultureInfo.InvariantCulture))).Append('\n');
            }
        }

        await Verify(text.ToString()).UseParameters(sampleId);
    }

    [Theory]
    [MemberData(nameof(SampleDatabases.All), MemberType = typeof(SampleDatabases))]
    public async Task Every_scenario_changes_completed_decisions_of_the_walkthrough(string sampleId)
    {
        var world = await QueryWorlds.GetAsync(sampleId);

        foreach (var scenario in QueryWorlds.Questions(sampleId).Scenarios)
        {
            var (state, _, error) = BreakItService.ApplyChanges(world, scenario.Changes);

            error.ShouldBeNull(scenario.Id);
            foreach (var change in scenario.Changes)
            {
                state!.Find(change.Step, change.TargetId).ShouldNotBeNull().Value.ShouldNotBe(world.State.Find(change.Step, change.TargetId)!.Value, scenario.Id);
            }
        }
    }

    [Fact]
    public async Task Refuses_changes_that_are_not_valid()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Chinook);

        BreakItService.ApplyChanges(world, []).Error.ShouldBe("Choose a decision to change.");
        BreakItService.ApplyChanges(world, [new DecisionChange(GuidedStepKind.AskQuestions, "x", new DecisionValue())]).Error.ShouldNotBeNull().ShouldContain("completed steps 1 to 4");
        BreakItService.ApplyChanges(world, [new DecisionChange(GuidedStepKind.ClassifyTables, "Nope", new DecisionValue(Role: Domain.Ontology.TableRole.Concept))]).Error.ShouldNotBeNull().ShouldContain("No item Nope");
        BreakItService.ApplyChanges(world, [new DecisionChange(GuidedStepKind.ClassifyTables, "Artist", new DecisionValue(Role: Domain.Ontology.TableRole.LinkTable))]).Error.ShouldNotBeNull().ShouldContain("two foreign keys");
    }

    [Fact]
    public void Reads_precomputed_traces_only_for_the_current_prompt_and_database()
    {
        var root = Directory.CreateTempSubdirectory("op-questions-");
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "demo", "precomputed"));
            File.Copy(Path.Combine(RepositoryPaths.Samples, "chinook", "questions.json"), Path.Combine(root.FullName, "demo", "questions.json"));
            File.WriteAllText(Path.Combine(root.FullName, "demo", "db.sqlite.sha256"), "abc  db.sqlite\n");
            var catalog = new FileQuestionCatalog(Options.Create(new SampleOptions { Path = root.FullName }), NullLogger<FileQuestionCatalog>.Instance);
            var current = new PrecomputedQueries(QueryPromptBuilder.Version, "m", "abc", DateTimeOffset.UnixEpoch, [], []);
            File.WriteAllText(Path.Combine(folder.FullName, FileQuestionCatalog.PrecomputedFileName), JsonSerializer.Serialize(current, JsonDefaults.Options));
            var stale = new FileQuestionCatalog(Options.Create(new SampleOptions { Path = root.FullName }), NullLogger<FileQuestionCatalog>.Instance);

            catalog.Find("demo")!.Questions.Count.ShouldBe(11);
            catalog.Find("missing").ShouldBeNull();
            catalog.Precomputed("demo").ShouldNotBeNull().Model.ShouldBe("m");
            File.WriteAllText(Path.Combine(folder.FullName, FileQuestionCatalog.PrecomputedFileName), JsonSerializer.Serialize(current with { PromptVersion = "old" }, JsonDefaults.Options));
            stale.Precomputed("demo").ShouldBeNull();
            stale.Precomputed("missing").ShouldBeNull();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
