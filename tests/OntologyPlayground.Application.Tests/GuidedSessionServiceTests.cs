using OntologyPlayground.Application.Guided;
using OntologyPlayground.Application.Pipeline;
using OntologyPlayground.Application.Sessions;
using OntologyPlayground.Application.Suggestions;
using OntologyPlayground.Application.Tests.Fakes;
using OntologyPlayground.Domain;
using OntologyPlayground.Domain.Guided;
using OntologyPlayground.Domain.Ontology;
using OntologyPlayground.Domain.Tests.Fixtures;

namespace OntologyPlayground.Application.Tests;

public sealed class GuidedSessionServiceTests
{
    private static readonly Walkthrough MusicWalkthrough = new("music",
    [
        new WalkthroughStep(GuidedStepKind.ClassifyTables, "Classify intro.",
        [
            Item("PlaylistTrack", Answers.Role(TableRole.LinkTable)),
            Item("Genre", Answers.Role(TableRole.Enumeration)),
            Item("Playlist", Answers.Role(TableRole.Concept)),
        ]),
        new WalkthroughStep(GuidedStepKind.NameConcepts, "Name intro.", [Item("Genre", Answers.Name("Genre", "Style"))]),
        new WalkthroughStep(GuidedStepKind.DefineRelationships, "Relationship intro.",
        [
            Item("Employee.ReportsTo", Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional], chain: true)),
            new WalkthroughItem(
                "Track.GenreId",
                Answers.Relationship("hasGenre", [PropertyCharacteristic.Functional]),
                "Genre is an enumeration.",
                [new WalkthroughAssumption(GuidedStepKind.ClassifyTables, "Genre", TableRole.Enumeration, null)]),
        ]),
    ]);

    private readonly InMemorySessionStore _store = new();
    private readonly FakeSqlGuard _guard = new();
    private readonly FakeKnowledgeGraphScheduler _scheduler = new();
    private readonly SessionId _sessionId = SessionId.New();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pending_items_reveal_nothing_until_answered()
    {
        var service = await CreateAsync(MusicWalkthrough);

        var step = (await service.GetStepAsync(_sessionId, GuidedStepKind.ClassifyTables, Token)).Value.ShouldNotBeNull();

        step.Status.ShouldBe(StepStatus.Current);
        step.Intro.ShouldBe("Classify intro.");
        step.Items.Count.ShouldBe(9);
        step.Items.ShouldAllBe(item => item.Status == ItemStatus.Pending && item.Reveal == null && item.Answer == null);
    }

    [Fact]
    public async Task Answering_reveals_the_suggestion_and_walkthrough_and_the_counter_scores_the_first_answer()
    {
        var service = await CreateAsync(MusicWalkthrough);

        var first = (await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.Concept), Token)).Value!;
        var changed = (await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "PlaylistTrack", Answers.Role(TableRole.LinkTable), Token)).Value!;

        var reveal = first.Reveal.ShouldNotBeNull();
        reveal.Suggestion.ProposedValue.Role.ShouldBe(TableRole.LinkTable);
        reveal.Suggestion.Rule.ShouldBe("C1");
        reveal.SuggestionMatch.IsMatch.ShouldBeFalse();
        reveal.Walkthrough.ShouldNotBeNull().Explanation.ShouldBe("Why PlaylistTrack.");
        first.FirstAnswerMatched.ShouldBe(false);
        changed.Answer!.Role.ShouldBe(TableRole.LinkTable);
        changed.Reveal!.Walkthrough!.Match!.IsMatch.ShouldBeTrue();
        changed.FirstAnswerMatched.ShouldBe(false);

        var counter = (await service.GetStepAsync(_sessionId, GuidedStepKind.ClassifyTables, Token)).Value!.Counter;
        counter.ShouldBe(new StepCounter(CounterBasis.Walkthrough, 0, 1, 0, 1, 9));
    }

    [Fact]
    public async Task Skipping_applies_the_suggestion_as_suggested_and_is_not_scored()
    {
        var service = await CreateAsync(MusicWalkthrough);

        var item = (await service.RevealAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Token)).Value!;

        item.Status.ShouldBe(ItemStatus.Skipped);
        item.Answer!.Role.ShouldBe(TableRole.Enumeration);
        item.FirstAnswerMatched.ShouldBeNull();
        var state = await GuidedStateAsync();
        state.Find(GuidedStepKind.ClassifyTables, "Genre")!.Provenance.Kind.ShouldBe(ProvenanceKind.Suggested);
        (await service.GetStepAsync(_sessionId, GuidedStepKind.ClassifyTables, Token)).Value!.Counter.Skipped.ShouldBe(1);
    }

    [Fact]
    public async Task Without_a_walkthrough_the_counter_compares_with_the_rule_suggestion()
    {
        var service = await CreateAsync(walkthrough: null);

        var item = (await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration), Token)).Value!;

        item.Reveal!.Walkthrough.ShouldBeNull();
        item.FirstAnswerMatched.ShouldBe(true);
        var counter = (await service.GetStepAsync(_sessionId, GuidedStepKind.ClassifyTables, Token)).Value!.Counter;
        (counter.Basis, counter.Matched, counter.Compared).ShouldBe((CounterBasis.Suggestion, 1, 1));
    }

    [Fact]
    public async Task The_ontology_follows_the_users_answer_even_when_it_differs()
    {
        var service = await CreateAsync(MusicWalkthrough);

        await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "OrderLine", Answers.Role(TableRole.LinkTable), Token);

        var ontology = (OntologyModel)_store.Artifacts[(_sessionId, SessionArtifact.Ontology)];
        ontology.Classes.ShouldNotContain(ontClass => ontClass.SourceTable == "OrderLine");
        ontology.ObjectProperties.ShouldContain(property => property.SourceForeignKeyId == "OrderLine" && property.Source == ObjectPropertySource.LinkTable);
        _store.Artifacts[(_sessionId, SessionArtifact.OntologyTurtle)].ShouldBe("# 8 classes");
    }

    [Fact]
    public async Task Making_a_table_with_attributes_a_link_table_warns_about_dropped_columns()
    {
        var service = await CreateAsync(MusicWalkthrough);

        var item = (await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "OrderLine", Answers.Role(TableRole.LinkTable), Token)).Value!;

        var warning = item.Reveal!.Warnings.ShouldHaveSingleItem();
        warning.Kind.ShouldBe("droppedAttributes");
        warning.Columns.ShouldBe(["Quantity"]);
    }

    [Fact]
    public async Task A_step_completes_only_when_every_item_is_answered_and_stays_editable()
    {
        var service = await CreateAsync(MusicWalkthrough);
        await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Enumeration), Token);

        var early = await service.CompleteAsync(_sessionId, GuidedStepKind.ClassifyTables, Token);
        await AnswerAllAsync(service, GuidedStepKind.ClassifyTables);
        var completed = await service.CompleteAsync(_sessionId, GuidedStepKind.ClassifyTables, Token);
        var late = await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Answers.Role(TableRole.Concept), Token);

        early.Outcome.ShouldBe(GuidedOutcome.StepIncomplete);
        early.Message.ShouldBe("8 item(s) still need an answer.");
        completed.Outcome.ShouldBe(GuidedOutcome.Ok);
        late.Outcome.ShouldBe(GuidedOutcome.Ok);
        late.Value!.Answer!.Role.ShouldBe(TableRole.Concept);
        late.Value.Impact.ShouldNotBeNull().ShouldBeEmpty();
        (await service.GetOverviewAsync(_sessionId, Token)).Value!.CurrentStep.ShouldBe(GuidedStepKind.NameConcepts);
        (await service.GetStepAsync(_sessionId, GuidedStepKind.DefineRelationships, Token)).Outcome.ShouldBe(GuidedOutcome.StepNotAvailable);
    }

    [Theory]
    [MemberData(nameof(InvalidAnswers))]
    public async Task Rejects_invalid_answers_with_a_reason(GuidedStepKind step, string target, DecisionValue answer, string reason)
    {
        var service = await CreateAsync(MusicWalkthrough);
        await AdvanceToAsync(service, step);

        var result = await service.SubmitAsync(_sessionId, step, target, answer, Token);

        result.Outcome.ShouldBe(GuidedOutcome.InvalidAnswer);
        result.Message.ShouldNotBeNull().ShouldContain(reason);
    }

    public static TheoryData<GuidedStepKind, string, DecisionValue, string> InvalidAnswers => new()
    {
        { GuidedStepKind.ClassifyTables, "Artist", Answers.Role(TableRole.LinkTable), "needs two foreign keys" },
        { GuidedStepKind.ClassifyTables, "Artist", Answers.Name("Artist"), "does not match this step" },
        { GuidedStepKind.NameConcepts, "Artist", Answers.Name("   "), "Enter a label" },
        { GuidedStepKind.DefineRelationships, "Employee.ReportsTo", Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional, PropertyCharacteristic.Transitive]), "does not allow a transitive relationship to be functional" },
        { GuidedStepKind.DefineRelationships, "Track.AlbumId", Answers.Relationship("appearsOn", chain: true), "only makes sense" },
        { GuidedStepKind.DefineRelationships, "Track.AlbumId", Answers.Relationship("appears on"), "must start with a letter" },
    };

    [Fact]
    public async Task Missing_indirect_chain_is_reported_on_the_card_and_not_counted_as_a_match()
    {
        var service = await CreateAsync(MusicWalkthrough);
        await AdvanceToAsync(service, GuidedStepKind.DefineRelationships);

        var item = (await service.SubmitAsync(_sessionId, GuidedStepKind.DefineRelationships, "Employee.ReportsTo", Answers.Relationship("reportsTo", [PropertyCharacteristic.Functional]), Token)).Value!;

        var match = item.Reveal!.Walkthrough!.Match!;
        match.IsMatch.ShouldBeFalse();
        var characteristics = match.Fields.Single(field => field.Field == DecisionField.Characteristics);
        characteristics.Missing.ShouldBe([DecisionMatcher.InferChainToken]);
        match.Fields.Single(field => field.Field == DecisionField.Name).Matched.ShouldBeTrue();
        item.FirstAnswerMatched.ShouldBe(false);
    }

    [Fact]
    public async Task Explanations_flag_assumptions_the_user_did_not_make_and_unknown_items_have_no_note()
    {
        var service = await CreateAsync(MusicWalkthrough);
        await AdvanceToAsync(service, GuidedStepKind.DefineRelationships, genreRole: TableRole.Concept);

        var genre = (await service.SubmitAsync(_sessionId, GuidedStepKind.DefineRelationships, "Track.GenreId", Answers.Relationship("hasGenre", [PropertyCharacteristic.Functional]), Token)).Value!;
        var album = (await service.SubmitAsync(_sessionId, GuidedStepKind.DefineRelationships, "Track.AlbumId", Answers.Relationship("appearsOn", [PropertyCharacteristic.Functional]), Token)).Value!;

        genre.Reveal!.Walkthrough!.Assumptions.ShouldBe([new AssumptionNote(GuidedStepKind.ClassifyTables, "Genre", "Enumeration", "Concept")]);
        album.Reveal!.Walkthrough!.Available.ShouldBeFalse();
        album.FirstAnswerMatched.ShouldBeNull();
    }

    [Fact]
    public async Task Sessions_that_are_still_running_or_missing_are_reported()
    {
        var service = await CreateAsync(MusicWalkthrough);
        await _store.SetStatusAsync(_sessionId, SessionStatus.Running, Token);

        (await service.GetStepAsync(_sessionId, GuidedStepKind.ClassifyTables, Token)).Outcome.ShouldBe(GuidedOutcome.NotReady);
        (await service.GetStepAsync(SessionId.New(), GuidedStepKind.ClassifyTables, Token)).Outcome.ShouldBe(GuidedOutcome.SessionNotFound);
        (await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "Nope", Answers.Role(TableRole.Concept), Token)).Outcome.ShouldBe(GuidedOutcome.NotReady);
    }

    private static WalkthroughItem Item(string target, DecisionValue expected) => new(target, expected, $"Why {target}.", []);

    private async Task<GuidedSessionService> CreateAsync(Walkthrough? walkthrough)
    {
        await _store.CreateFromSampleAsync(_sessionId, FakeSampleCatalog.Chinook, Token);
        await _store.WriteArtifactAsync(_sessionId, SessionArtifact.Schema, new SessionSchema(MusicSchema.Schema, []), Token);
        await _store.SetStatusAsync(_sessionId, SessionStatus.Completed, Token);
        return new GuidedSessionService(
            _store,
            new SuggestionMerger(new DeterministicSuggestionEngine(), SuggestionPolicySettings.Default),
            new FakeWalkthroughRepository(walkthrough),
            new StubAdapters(),
            new PipelineSettings(PipelineSettings.DefaultBaseIri),
            new SessionLocks(),
            FakeKnowledgeGraphScheduler.Access(_guard, _scheduler));
    }

    private async Task AnswerAllAsync(GuidedSessionService service, GuidedStepKind step)
    {
        var items = (await service.GetStepAsync(_sessionId, step, Token)).Value!.Items;
        foreach (var item in items.Where(item => item.Status == ItemStatus.Pending))
        {
            await service.RevealAsync(_sessionId, step, item.TargetId, Token);
        }
    }

    private async Task AdvanceToAsync(GuidedSessionService service, GuidedStepKind target, TableRole genreRole = TableRole.Enumeration)
    {
        await service.SubmitAsync(_sessionId, GuidedStepKind.ClassifyTables, "Genre", Answers.Role(genreRole), Token);
        foreach (var step in GuidedSessionState.AvailableSteps.TakeWhile(step => step != target))
        {
            await AnswerAllAsync(service, step);
            (await service.CompleteAsync(_sessionId, step, Token)).Outcome.ShouldBe(GuidedOutcome.Ok);
        }
    }

    private async Task<GuidedSessionState> GuidedStateAsync() =>
        (await _store.ReadArtifactAsync<GuidedSessionState>(_sessionId, SessionArtifact.Guided, Token)).ShouldNotBeNull();
}
