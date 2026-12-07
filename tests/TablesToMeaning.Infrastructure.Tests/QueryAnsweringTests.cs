using TablesToMeaning.Application.Querying;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.Infrastructure.Tests.Fixtures;
using TablesToMeaning.Tests.Shared;

namespace TablesToMeaning.Infrastructure.Tests;

/// <summary>Answering questions on the bundled samples with a scripted model: linking, coverage, paths, macros, repairs.</summary>
public sealed class QueryAnsweringTests
{
    private const string AverageInvoice = """
        SELECT c.Country, ROUND({{metric:average-order-value}}, 2) AS aov
        FROM InvoiceLine il JOIN Invoice i ON i.InvoiceId = il.InvoiceId JOIN Customer c ON c.CustomerId = i.CustomerId
        GROUP BY c.Country ORDER BY aov DESC LIMIT 5
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Answers_with_a_metric_macro_and_matches_the_gold_result()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Chinook);
        var llm = new ScriptedLlm(call => call.IsLinking
            ? ScriptedLlm.Links(("average invoice value", "metric.average-order-value"), ("country", "Customer.Country"), ("customers", "Customer"))
            : ScriptedLlm.Sql(AverageInvoice));

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "What is the average invoice value for customers in each country? Show the top five.", QueryCondition.Ontology, llm, Token);

        trace.Outcome.ShouldBe(QueryOutcome.Answered);
        trace.Links.Select(link => link.Kind).ShouldBe([LinkKind.Metric, LinkKind.Attribute, LinkKind.Concept]);
        trace.Paths.ShouldNotBeEmpty();
        trace.Paths.ShouldAllBe(path => path.FromClassId == "InvoiceLine" && path.Count == 1);
        trace.MetricIds.ShouldBe(["average-order-value"]);
        trace.Sql.ShouldNotBeNull().ShouldContain("(SUM(il.UnitPrice * il.Quantity) / COUNT(DISTINCT il.InvoiceId))");
        trace.Result!.Rows[0][0].ShouldBe("Chile");
        trace.Elements.Select(element => element.Id).ShouldContain("metric.average-order-value");
        trace.Usage!.Calls.ShouldBe(2);
        llm.Requests[1].Messages[0].Text.ShouldContain("{{metric:average-order-value}}");

        var question = QueryWorlds.Questions(SampleDatabases.Chinook).Find("c5")!;
        (await new GoldAnswers().VerdictAsync(QueryWorlds.Answering(), world, SampleDatabases.Chinook, question, trace, Token)).Correct.ShouldBeTrue();
    }

    [Fact]
    public async Task Repairs_what_the_guard_or_the_macros_refuse_and_gives_up_after_two_rounds()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Chinook);
        var repaired = new ScriptedLlm(call => call switch
        {
            { IsLinking: true } => ScriptedLlm.Links(("revenue", "metric.revenue")),
            { Round: 0 } => ScriptedLlm.Sql("SELECT {{metric:revenue}} FROM Invoice"),
            { Round: 1 } => ScriptedLlm.Sql("SELECT Nope FROM InvoiceLine"),
            _ => ScriptedLlm.Sql("SELECT {{metric:revenue}} AS revenue FROM InvoiceLine"),
        });
        var hopeless = new ScriptedLlm(call => call.IsLinking ? ScriptedLlm.Links(("revenue", "metric.revenue")) : "not json");

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "What is the total revenue?", QueryCondition.Ontology, repaired, Token);
        var failed = await QueryWorlds.Answering().AnswerAsync(world, "What is the total revenue?", QueryCondition.Ontology, hopeless, Token);

        trace.Outcome.ShouldBe(QueryOutcome.Answered);
        trace.Attempts.Count.ShouldBe(3);
        trace.Attempts[0].Error.ShouldNotBeNull().ShouldContain("must read InvoiceLine");
        trace.Attempts[1].Error.ShouldNotBeNull().ShouldContain("Nope");
        repaired.Requests[^1].Messages[^1].Text.ShouldContain("did not work");
        Convert.ToDouble(trace.Result!.Rows[0][0], System.Globalization.CultureInfo.InvariantCulture).ShouldBe(2328.6, 0.01);
        failed.Outcome.ShouldBe(QueryOutcome.Failed);
        failed.Message.ShouldNotBeNull().ShouldContain("not valid JSON");
        failed.Usage!.Calls.ShouldBe(4);
    }

    [Fact]
    public async Task Refuses_a_question_the_ontology_does_not_cover_without_asking_for_sql()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var llm = new ScriptedLlm(_ => ScriptedLlm.Links([("aircraft", "ACT")], [("fuel", true)]));
        var nothing = new ScriptedLlm(_ => ScriptedLlm.Links([], [("weather", false)]));

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "How much fuel did each aircraft burn?", QueryCondition.Ontology, llm, Token);
        var empty = await QueryWorlds.Answering().AnswerAsync(world, "Weather?", QueryCondition.Ontology, nothing, Token);

        trace.Outcome.ShouldBe(QueryOutcome.NotCovered);
        trace.Unlinked.ShouldBe([new UnlinkedTerm("fuel", true)]);
        llm.Requests.Count.ShouldBe(1);
        empty.Outcome.ShouldBe(QueryOutcome.NotCovered);
        var question = QueryWorlds.Questions(SampleDatabases.Aero).Find("a-x1")!;
        (await new GoldAnswers().VerdictAsync(QueryWorlds.Answering(), world, SampleDatabases.Aero, question, trace, Token)).Correct.ShouldBeTrue();
    }

    [Fact]
    public async Task Schema_only_sends_the_create_table_statements_and_nothing_from_the_ontology()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var llm = new ScriptedLlm(call => ScriptedLlm.Sql("SELECT COUNT(*) FROM ACT WHERE STS_CD = 'M'"));

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "How many aircraft are in maintenance?", QueryCondition.SchemaOnly, llm, Token);

        var prompt = llm.Requests.Single().Messages[0].Text;
        prompt.ShouldContain("CREATE TABLE ACT (");
        prompt.ShouldNotContain("FOREIGN KEY", Case.Sensitive, "aero declares no foreign keys; inferred ones are not in a DDL dump");
        prompt.ShouldNotContain("MNT", Case.Sensitive);
        prompt.ShouldNotContain("Aircraft Status", Case.Sensitive);
        trace.Elements.ShouldBeEmpty();
        trace.Links.ShouldBeEmpty();
        trace.Result!.Rows[0][0].ShouldBe(0L);
        (await new GoldAnswers().VerdictAsync(QueryWorlds.Answering(), world, SampleDatabases.Aero, QueryWorlds.Questions(SampleDatabases.Aero).Find("a4")!, trace, Token)).Correct.ShouldBeFalse();
    }

    [Fact]
    public async Task The_ontology_prompt_carries_values_paths_notes_and_escapes_the_question()
    {
        var aero = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var northwind = await QueryWorlds.GetAsync(SampleDatabases.Northwind);
        var links = new List<ConceptLink> { new("in maintenance", "AircraftInMaintenance", LinkKind.ValueClass, "Aircraft (In maintenance)"), new("aircraft", "ACT", LinkKind.Concept, "Aircraft") };

        var linking = QueryPromptBuilder.LinkMessage(aero, "Which <b>aircraft</b> are in maintenance?");
        var sql = QueryPromptBuilder.OntologySqlMessage(aero, "How many aircraft are in maintenance?", links, []);
        var openOrders = QueryPromptBuilder.OntologySqlMessage(northwind, "How many orders are still open?", [new ConceptLink("orders", "Orders", LinkKind.Concept, "Order")], []);

        linking.ShouldContain("&lt;b&gt;aircraft&lt;/b&gt;");
        linking.ShouldContain("ACT_STS=MNT: <data>In maintenance</data>");
        linking.ShouldContain("AircraftInMaintenance: Aircraft (In maintenance)");
        sql.ShouldContain("Aircraft (In maintenance): rows of ACT whose STS_CD is &#39;MNT&#39;");
        sql.ShouldContain("MNT = In maintenance");
        openOrders.ShouldContain("Orders.ShippedDate:");
        aero.Elements["FLT.departsFrom"].Kind.ShouldBe(LinkKind.Relationship);
    }

    [Fact]
    public async Task Equally_short_paths_are_all_offered_with_their_joins_and_the_trace_shows_the_one_used()
    {
        // a10 in M5: three equally short paths join a flight leg to an airline; the prompt offered only the first
        // (through the crew), so the query and the trace followed it although the question means the flight's airline.
        var world = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var llm = new ScriptedLlm(call => call.IsLinking
            ? ScriptedLlm.Links(("punctual", "metric.on-time-performance"), ("airline", "ARL"))
            : ScriptedLlm.Sql("SELECT a.ARL_NM, {{metric:on-time-performance}} AS on_time FROM FLT_LEG l JOIN FLT f ON f.FLT_NO = l.FLT_NO JOIN ARL a ON a.ARL_CD = f.ARL_CD GROUP BY a.ARL_CD"));

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "How punctual is each airline?", QueryCondition.Ontology, llm, Token);

        var prompt = llm.Requests[1].Messages[0].Text;
        var path = trace.Paths.ShouldHaveSingleItem();
        path.Count.ShouldBeGreaterThan(1);
        var alternatives = path.Alternatives.ShouldNotBeNull();
        prompt.ShouldContain($"{path.Count} equally short paths; choose the one the question means: (1) ");
        for (var index = 1; index <= alternatives.Count; index++)
        {
            prompt.ShouldContain($"({index}) Flight Leg");
        }

        prompt.ShouldContain("FLT_LEG.FLT_NO = FLT.FLT_NO");
        prompt.ShouldContain("table CRW_MBR", Case.Sensitive, "classes on the other alternatives are in the context too");
        path.Resolved.ShouldBeTrue();
        path.Steps.Select(step => step.ToClassId).ShouldBe(["FLT", "ARL"]);
        path.CandidatePaths().ShouldHaveSingleItem();
        trace.Elements.Select(element => element.Id).ShouldNotContain("CRW_MBR", "only the path the query used counts once it is known");
        var question = QueryWorlds.Questions(SampleDatabases.Aero).Find("a10")!;
        (await new GoldAnswers().VerdictAsync(QueryWorlds.Answering(), world, SampleDatabases.Aero, question, trace, Token)).Correct.ShouldBeTrue();
    }

    [Fact]
    public async Task Fingerprints_do_not_depend_on_the_base_iri()
    {
        // A value class's definition holds an IRI; written relative to the namespace, another Ontology:BaseIri (or the
        // rename to tables-to-meaning) leaves the precomputed traces current.
        var current = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var elsewhere = await QueryWorlds.BuildAsync(SampleDatabases.Aero, null, "https://ontology.example.dev/");
        string[] ids = ["AircraftInMaintenance", "ACT", "FLT.departsFrom", "metric.on-time-performance"];

        elsewhere.Ontology.BaseIri.ShouldNotBe(current.Ontology.BaseIri);
        elsewhere.Fingerprints(ids).ShouldBe(current.Fingerprints(ids));
        current.Fingerprints(ids).Count.ShouldBe(ids.Length);
    }

    [Fact]
    public async Task A_declined_answer_and_the_function_list_match_the_guard()
    {
        var world = await QueryWorlds.GetAsync(SampleDatabases.Chinook);

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "Anything?", QueryCondition.Ontology, new ScriptedLlm(_ => null), Token);
        var schemaOnly = await QueryWorlds.Answering().AnswerAsync(world, "Anything?", QueryCondition.SchemaOnly, new ScriptedLlm(_ => null), Token);

        trace.Outcome.ShouldBe(QueryOutcome.Declined);
        schemaOnly.Outcome.ShouldBe(QueryOutcome.Declined);
        QueryPromptBuilder.Functions.ShouldAllBe(function => SqliteGuardedExecutor.AllowedFunctions.Contains(function));
    }

    [Fact]
    public async Task A_metric_brings_its_certified_joins_and_paths_to_every_table_it_reads()
    {
        // First measurement, aero a2: the context had no FLT_LEG → ACT → ACT_TYP joins, and the model invented one.
        var world = await QueryWorlds.GetAsync(SampleDatabases.Aero);
        var llm = new ScriptedLlm(call => call.IsLinking
            ? ScriptedLlm.Links(("load factor", "metric.load-factor"), ("airline", "ARL"))
            : ScriptedLlm.Sql("SELECT a.ARL_NM, {{metric:load-factor}} AS load_factor FROM FLT_LEG l JOIN ACT c ON c.ACT_REG = l.ACT_REG JOIN ACT_TYP t ON t.TYP_CD = c.TYP_CD JOIN ARL a ON a.ARL_CD = c.ARL_CD GROUP BY a.ARL_CD"));

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "What was the load factor of each operating airline?", QueryCondition.Ontology, llm, Token);

        world.Elements["metric.load-factor"].ClassIds.ShouldBe(["FLT_LEG", "ACT", "ACT_TYP"]);
        trace.Paths.Select(path => path.ToClassId).ShouldBe(["ACT", "ACT_TYP", "ARL"]);
        var prompt = llm.Requests[1].Messages[0].Text;
        prompt.ShouldContain("certified joins FLT_LEG.ACT_REG = ACT.ACT_REG, ACT.TYP_CD = ACT_TYP.TYP_CD");
        prompt.ShouldContain("Aircraft ofType Aircraft Type");
        trace.Result!.Rows.Count.ShouldBe(8);
        (await new GoldAnswers().VerdictAsync(QueryWorlds.Answering(), world, SampleDatabases.Aero, QueryWorlds.Questions(SampleDatabases.Aero).Find("a2")!, trace, Token)).Correct.ShouldBeTrue();
    }

    [Fact]
    public async Task Linking_sees_the_notes_on_the_data_and_treats_states_as_filters()
    {
        // First measurement, northwind n5: "still open" was refused as a missing concept; the note that explains it was
        // only in the SQL prompt.
        var world = await QueryWorlds.GetAsync(SampleDatabases.Northwind);
        var llm = new ScriptedLlm(call => call.IsLinking
            ? ScriptedLlm.Links(("orders", "Orders"), ("still open", "Orders.ShippedDate"))
            : ScriptedLlm.Sql("SELECT COUNT(*) FROM Orders WHERE ShippedDate IS NULL"));

        var trace = await QueryWorlds.Answering().AnswerAsync(world, "How many orders are still open?", QueryCondition.Ontology, llm, Token);

        var linking = llm.Requests[0];
        linking.System.ShouldContain("A state or a\ncondition on a column (open, active, late, cancelled) is a filter on an attribute, not a missing concept", Case.Sensitive);
        linking.Messages[0].Text.ShouldContain("<notes>\nattribute Orders.ShippedDate: ");
        trace.Outcome.ShouldBe(QueryOutcome.Answered);
        trace.Links.ShouldContain(link => link.Kind == LinkKind.Attribute && link.ElementId == "Orders.ShippedDate");
        (await new GoldAnswers().VerdictAsync(QueryWorlds.Answering(), world, SampleDatabases.Northwind, QueryWorlds.Questions(SampleDatabases.Northwind).Find("n5")!, trace, Token)).Correct.ShouldBeTrue();
    }
}
