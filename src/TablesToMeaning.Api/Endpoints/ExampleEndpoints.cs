using TablesToMeaning.Api.Contracts;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Querying;

namespace TablesToMeaning.Api.Endpoints;

/// <summary>
/// The read-only example on the start page: a sample's walkthrough ontology and a few of its ready-made questions with
/// the traces prepared once (no model, no query runs).
/// </summary>
public static class ExampleEndpoints
{
    private const int MaxQuestions = 4;

    /// <summary>Maps the endpoint.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The same route builder, for chaining.</returns>
    public static IEndpointRouteBuilder MapExampleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet($"{ApiFallbackEndpoints.ApiPrefix}/example/{{sampleId}}", ExampleAsync);
        return endpoints;
    }

    private static async Task<IResult> ExampleAsync(string sampleId, IAgentSampleWorlds worlds, IQuestionCatalog catalog, TimeProvider time, CancellationToken cancellationToken)
    {
        if (await worlds.GetAsync(sampleId, cancellationToken) is not { } world)
        {
            return GuidedResults.Problem(TablesToMeaning.Application.Errors.UserError.Of("session.unknownSample"), StatusCodes.Status404NotFound);
        }

        var questions = catalog.Find(sampleId)?.Questions ?? [];
        var precomputed = catalog.Precomputed(sampleId);
        var answers = questions
            .Where(question => question.Expect == QuestionExpectation.Answer)
            .Select(question => (Question: question, Trace: precomputed?.Find(question.Id)?.Ontology))
            .Where(pair => pair.Trace is { Outcome: QueryOutcome.Answered })
            .Take(MaxQuestions)
            .Select(pair => new AnswerView(pair.Question.Id, pair.Question.Id, pair.Question.Question, new TraceView(pair.Trace!, TraceFreshness.Current, [], null), null, time.GetUtcNow()))
            .ToList();
        return TypedResults.Ok(new WatchDto(world.Title, world.Description, OntologyDto.From(world.World.Ontology), answers));
    }
}
