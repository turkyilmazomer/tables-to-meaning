using System.Text.Json.Nodes;
using TablesToMeaning.Application.Guided;
using TablesToMeaning.Application.Llm;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Sessions;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Application.Tests.Fakes;
using TablesToMeaning.Application.UseCases;
using TablesToMeaning.Domain;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Domain.Ontology;
using TablesToMeaning.Domain.Suggestions;
using TablesToMeaning.Domain.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Application.Tests;

public sealed class LlmUseCaseTests
{
    private const string UserKey = "sk-user-supplied";

    private static readonly FakeLlmClient Client = new()
    {
        Script = call => call.Table == "Album"
            ? FakeLlmClient.Changed(call, answer => answer["candidateReferences"] = new JsonArray(new JsonObject
            {
                ["column"] = "Title",
                ["targetTable"] = "Genre",
                ["targetColumn"] = "GenreId",
                ["name"] = "classifiedAs",
                ["confidence"] = 0.7,
                ["rationale"] = "Values look like genre keys.",
            }))
            : null,
    };

    private readonly InMemorySessionStore _store = new();
    private readonly StubAdapters _adapters = new();
    private readonly SessionLocks _locks = new();
    private readonly SessionId _sessionId = SessionId.New();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Generating_without_a_provider_fails_and_writes_nothing()
    {
        await StartAsync();

        var result = await Generate(new FakeLlmClientFactory(null)).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, null, null, Token);

        result.Outcome.ShouldBe(GuidedOutcome.ProviderUnavailable);
        _store.Artifacts.Keys.ShouldNotContain((_sessionId, SessionArtifact.Suggestions));
    }

    [Fact]
    public async Task Generating_stores_suggestions_adds_confirmed_references_and_reports_progress()
    {
        await StartAsync();
        var factory = new FakeLlmClientFactory(null, withUserKey: Client);
        var progress = new List<LlmProgress>();

        var result = await Generate(factory).ExecuteAsync(_sessionId, LlmDataPolicy.Full, UserKey, null, update =>
        {
            progress.Add(update);
            return Task.CompletedTask;
        }, Token);

        result.Outcome.ShouldBe(GuidedOutcome.Ok);
        result.Value!.ServedModels.ShouldBe([FakeLlmClient.Model]);
        factory.Keys.ShouldBe([UserKey]);
        progress.Select(update => update.Done).ShouldBe(Enumerable.Range(1, MusicSchema.Schema.Tables.Count));
        _adapters.ValidatedCandidates.Single().FromColumn.ShouldBe("Title");
        var schema = (SessionSchema)_store.Artifacts[(_sessionId, SessionArtifact.Schema)];
        schema.Schema.ForeignKeys.ShouldContain(foreignKey => foreignKey.Id == "Album.Title->Genre.GenreId");
        _store.Artifacts.Keys.ShouldContain((_sessionId, SessionArtifact.Suggestions));
        _store.Artifacts.Keys.ShouldContain((_sessionId, SessionArtifact.Ontology));
    }

    [Fact]
    public async Task Regenerating_replaces_the_earlier_proposed_references()
    {
        await StartAsync();
        var generate = Generate(new FakeLlmClientFactory(Client));

        await generate.ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, null, null, Token);
        await generate.ExecuteAsync(_sessionId, LlmDataPolicy.SchemaOnly, null, null, null, Token);

        var schema = (SessionSchema)_store.Artifacts[(_sessionId, SessionArtifact.Schema)];
        schema.Schema.ForeignKeys.Count(foreignKey => foreignKey.Id == "Album.Title->Genre.GenreId").ShouldBe(1);
        ((LlmSuggestionSet)_store.Artifacts[(_sessionId, SessionArtifact.Suggestions)]).Run.DataPolicy.ShouldBe(LlmDataPolicy.SchemaOnly);
    }

    [Fact]
    public async Task Status_reports_the_provider_the_run_and_whether_generation_is_still_possible()
    {
        var guided = await StartAsync();
        var factory = new FakeLlmClientFactory(Client);
        var status = new GetLlmStatus(_store, factory);

        var before = (await status.ExecuteAsync(_sessionId, Token)).Value!;
        await Generate(factory).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, null, null, Token);
        var after = (await status.ExecuteAsync(_sessionId, Token)).Value!;
        await guided.AutoAsync(_sessionId, Token);
        var completed = (await status.ExecuteAsync(_sessionId, Token)).Value!;

        (before.Run, before.AiTables, before.CanGenerate).ShouldBe((null, 0, true));
        before.Configured!.Model.ShouldBe(FakeLlmClient.Model);
        after.Run!.RequestedModel.ShouldBe(FakeLlmClient.Model);
        (after.AiTables, after.AiReferences).ShouldBe((MusicSchema.Schema.Tables.Count, 1));
        completed.CanGenerate.ShouldBeFalse();
        (await status.ExecuteAsync(SessionId.New(), Token)).Outcome.ShouldBe(GuidedOutcome.SessionNotFound);
    }

    [Fact]
    public async Task Generating_after_step_one_is_completed_is_refused()
    {
        var guided = await StartAsync();
        await guided.AutoAsync(_sessionId, Token);

        var result = await Generate(new FakeLlmClientFactory(Client)).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, null, null, Token);

        result.Outcome.ShouldBe(GuidedOutcome.StepReadOnly);
        result.Message.ShouldBe("AI suggestions can only be generated before step 1 is completed.");
    }

    [Fact]
    public async Task Preview_lists_the_exact_messages_and_estimates_the_cost()
    {
        await StartAsync();
        var preview = new PreviewLlmPayload(_store, new FakeLlmClientFactory(Client));

        var result = (await preview.ExecuteAsync(_sessionId, LlmDataPolicy.SchemaOnly, null, Token)).Value!;

        result.System.ShouldBe(PromptBuilder.System);
        result.Tables.Count.ShouldBe(MusicSchema.Schema.Tables.Count);
        result.Tables.ShouldAllBe(table => table.User.Contains("sample values are not available") && table.EstimatedInputTokens > 0);
        result.EstimatedOutputTokens.ShouldBePositive();
        result.EstimatedCostUsd.ShouldBePositive();
        (await new PreviewLlmPayload(_store, new FakeLlmClientFactory(null)).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, Token)).Value!.EstimatedCostUsd.ShouldBe(0);
        (await preview.ExecuteAsync(SessionId.New(), LlmDataPolicy.Full, null, Token)).Outcome.ShouldBe(GuidedOutcome.SessionNotFound);
    }

    [Fact]
    public async Task A_run_can_use_any_offered_model_and_the_preview_prices_the_chosen_one()
    {
        await StartAsync();
        var expensive = new LlmProviderInfo("Fake", "fake-large", 40m, 200m);
        var factory = new FakeLlmClientFactory(Client, models: [Client.Info, expensive]);
        var preview = new PreviewLlmPayload(_store, factory);

        var standard = (await preview.ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, Token)).Value!;
        var large = (await preview.ExecuteAsync(_sessionId, LlmDataPolicy.Full, "fake-large", Token)).Value!;
        var unknownPreview = await preview.ExecuteAsync(_sessionId, LlmDataPolicy.Full, "gpt-test", Token);
        var unknownRun = await Generate(factory).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, "gpt-test", null, Token);
        var run = await Generate(factory).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, "fake-large", null, Token);

        large.Provider.ShouldBe(expensive);
        large.EstimatedCostUsd.ShouldBeGreaterThan(standard.EstimatedCostUsd);
        unknownPreview.Outcome.ShouldBe(GuidedOutcome.InvalidAnswer);
        unknownRun.Outcome.ShouldBe(GuidedOutcome.InvalidAnswer);
        run.Outcome.ShouldBe(GuidedOutcome.Ok);
        factory.RequestedModels.ShouldBe(["fake-large"]);
    }

    [Fact]
    public async Task Show_suggestion_applies_the_AI_proposal_when_the_step_puts_the_AI_first()
    {
        var guided = await StartWithSuggestionsAsync(SuggestionPolicySettings.Default);

        var genre = (await guided.RevealAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Token)).Value!;

        var reveal = genre.Reveal!;
        reveal.Suggestion.ProposedValue.Role.ShouldBe(TableRole.Enumeration);
        reveal.LlmSuggestion!.ProposedValue.Role.ShouldBe(TableRole.Concept);
        reveal.LlmSuggestion.Provenance.Evidence[0].ShouldBe(new Evidence("llm-model", FakeLlmClient.Model));
        reveal.AppliedSource.ShouldBe(SuggestionSource.Llm);
        genre.Answer!.Role.ShouldBe(TableRole.Concept);
    }

    [Fact]
    public async Task Show_suggestion_applies_the_rule_when_the_step_puts_rules_first()
    {
        var policy = new SuggestionPolicySettings(SuggestionPolicySettings.DefaultThreshold, new Dictionary<GuidedStepKind, StepPolicy> { [GuidedStepKind.ClassifyTables] = StepPolicy.RuleFirst });
        var guided = await StartWithSuggestionsAsync(policy);

        var genre = (await guided.RevealAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Token)).Value!;

        genre.Reveal!.AppliedSource.ShouldBe(SuggestionSource.Rule);
        genre.Reveal.LlmSuggestion.ShouldNotBeNull();
        genre.Answer!.Role.ShouldBe(TableRole.Enumeration);
    }

    [Theory]
    [InlineData(StepPolicy.RuleFirst, "Track", SuggestionSource.Llm)]
    [InlineData(StepPolicy.RuleFirst, "PlaylistTrack", SuggestionSource.Rule)]
    [InlineData(StepPolicy.RulesOnly, "Track", SuggestionSource.Rule)]
    public async Task Rule_first_lets_the_AI_replace_only_default_rule_outcomes(StepPolicy stepPolicy, string table, SuggestionSource expected)
    {
        var policy = new SuggestionPolicySettings(SuggestionPolicySettings.DefaultThreshold, new Dictionary<GuidedStepKind, StepPolicy> { [GuidedStepKind.ClassifyTables] = stepPolicy });
        var guided = await StartWithSuggestionsAsync(policy);

        var item = (await guided.RevealAsync(_sessionId, GuidedStepKind.ClassifyTables, table, Token)).Value!;

        item.Reveal!.AppliedSource.ShouldBe(expected);
    }

    [Fact]
    public async Task An_AI_proposal_below_the_threshold_falls_back_to_the_rule()
    {
        var policy = new SuggestionPolicySettings(0.9, new Dictionary<GuidedStepKind, StepPolicy>());
        var guided = await StartWithSuggestionsAsync(policy);

        var genre = (await guided.RevealAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Token)).Value!;

        genre.Reveal!.AppliedSource.ShouldBe(SuggestionSource.Rule);
    }

    [Fact]
    public async Task Without_a_walkthrough_the_counter_compares_answers_with_the_applied_suggestion()
    {
        var guided = await StartWithSuggestionsAsync(SuggestionPolicySettings.Default);

        var answered = (await guided.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Concept), Token)).Value!;
        var counter = (await guided.GetStepAsync(_sessionId, GuidedStepKind.ClassifyTables, Token)).Value!.Counter;

        answered.Reveal!.LlmMatch!.IsMatch.ShouldBeTrue();
        answered.Reveal.SuggestionMatch.IsMatch.ShouldBeFalse();
        (counter.Basis, counter.Matched, counter.Compared).ShouldBe((CounterBasis.Suggestion, 1, 1));
    }

    [Fact]
    public async Task Auto_mode_completes_steps_one_to_four_and_marks_what_was_not_reviewed()
    {
        var guided = await StartWithSuggestionsAsync(SuggestionPolicySettings.Default);

        var overview = (await new RunAutoMode(guided).ExecuteAsync(_sessionId, Token)).Value!;

        overview.CurrentStep.ShouldBe(GuidedStepKind.AskQuestions);
        var state = (GuidedSessionState)_store.Artifacts[(_sessionId, SessionArtifact.Guided)];
        state.Decisions.ShouldAllBe(decision => decision.Skipped);
        var genre = state.Find(GuidedStepKind.ClassifyTables, "Genre")!;
        genre.Provenance.Kind.ShouldBe(ProvenanceKind.LlmSuggested);
        genre.Provenance.Rationale.ShouldBe("AI suggestion applied without user review.");
        state.Find(GuidedStepKind.NameConcepts, "Genre")!.Value.Name!.Label.ShouldBe("Genre Label");
    }

    [Fact]
    public async Task Auto_mode_without_AI_suggestions_applies_the_rules()
    {
        var guided = await StartAsync();

        await guided.AutoAsync(_sessionId, Token);

        var state = (GuidedSessionState)_store.Artifacts[(_sessionId, SessionArtifact.Guided)];
        var genre = state.Find(GuidedStepKind.ClassifyTables, "Genre")!;
        genre.Value.Role.ShouldBe(TableRole.Enumeration);
        genre.Provenance.Rationale.ShouldBe("Rule suggestion applied without user review.");
        (await guided.AutoAsync(SessionId.New(), Token)).Outcome.ShouldBe(GuidedOutcome.SessionNotFound);
    }

    private async Task<GuidedSessionService> StartWithSuggestionsAsync(SuggestionPolicySettings policy)
    {
        var guided = await StartAsync(policy);
        await Generate(new FakeLlmClientFactory(Client), guided).ExecuteAsync(_sessionId, LlmDataPolicy.Full, null, null, null, Token);
        return guided;
    }

    private async Task<GuidedSessionService> StartAsync(SuggestionPolicySettings? policy = null)
    {
        await _store.CreateFromSampleAsync(_sessionId, FakeSampleCatalog.Chinook, Token);
        await _store.WriteArtifactAsync(_sessionId, SessionArtifact.Schema, new SessionSchema(MusicSchema.Schema, []), Token);
        await _store.SetStatusAsync(_sessionId, SessionStatus.Completed, Token);
        return Guided(policy ?? SuggestionPolicySettings.Default);
    }

    private GuidedSessionService Guided(SuggestionPolicySettings policy) => new(
        _store,
        new SuggestionMerger(new DeterministicSuggestionEngine(), policy),
        new FakeWalkthroughRepository(null),
        _adapters,
        new PipelineSettings(PipelineSettings.DefaultBaseIri),
        _locks,
        FakeKnowledgeGraphScheduler.Access());

    private GenerateLlmSuggestions Generate(FakeLlmClientFactory factory, GuidedSessionService? guided = null) =>
        new(_store, factory, new LlmSuggestionService(TimeProvider.System), _adapters.AsAdapters(), guided ?? Guided(SuggestionPolicySettings.Default));
}
