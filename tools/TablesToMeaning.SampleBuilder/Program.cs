using Microsoft.Data.Sqlite;
using TablesToMeaning.SampleBuilder;

const string Usage = """
    TablesToMeaning.SampleBuilder

    Usage:
      sample-builder <command> [--repo <path>] [--update-checksum]

    Commands:
      build-northwind   Build samples/northwind/db.sqlite from the vendored create.sql and verify its SHA-256.
      fetch-chinook     Download the pinned Chinook release asset to samples/chinook/db.sqlite and verify its SHA-256.
      seed-aero         Generate the synthetic samples/aero/db.sqlite from source/reference-data.json and verify its SHA-256.
      verify-samples    Verify every committed sample database against its .sha256 file.
      precompute        Call the real model for one sample and store its suggestions under samples/<id>/precomputed/.
                        Refused in CI. Needs `ant auth login` or ANTHROPIC_API_KEY. Options: --sample <id>
                        --data-policy full|schema-only --model <id> (default claude-opus-5-5) --max-cost <usd> (default 5).
                        --provider ollama runs a local model instead (--model, default qwen3:8b; --endpoint, default
                        http://localhost:11434) and stores precomputed/evaluation/llm-<policy>.local.json.
      evaluate          Compare rules, stored AI suggestions and combined policies with the walkthroughs and write
                        docs/evaluation.md. Reads files only. Option: --samples <id,id>.
      precompute-queries
                        Answer a sample's questions.json with the real model, with the ontology and schema-only, and
                        store the traces under samples/<id>/precomputed/ (queries.json for the default model, used by
                        the Explore path; evaluation/queries.<model>.json always). Refused in CI. Options: --sample <id>
                        --model <id> (default claude-sonnet-5-5) --repeats <n> (default 1) --max-cost <usd> (default 3);
                        --dry-run prints the estimate without calling the model.
      evaluate-queries  Compare the stored traces with the gold queries and write docs/query-evaluation.md.
                        Reads files only. Option: --samples <id,id>.
      refresh-fingerprints
                        Recompute the element fingerprints stored with the precomputed traces (queries.json) after a
                        change to how fingerprints are computed. Reads and writes files only; no model is called.
                        Option: --samples <id,id>.
      record-predictions
                        Write the SHA-256 of every questions.json into docs/query-evaluation.md before the model runs
                        (once; never overwritten). evaluate-queries keeps the record and checks the files against it.

    Options:
      --repo <path>       Repository root (default: nearest parent containing TablesToMeaning.slnx).
      --update-checksum   Write the computed checksum instead of failing on mismatch (use deliberately).
    """;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancellation.Cancel();
};

if (!CommandLine.TryParse(args, out var command))
{
    Console.WriteLine(Usage);
    return ExitCodes.Usage;
}

try
{
    return await RunAsync(command, Usage, cancellation.Token);
}
catch (Exception exception) when (IsExpected(exception))
{
    await Console.Error.WriteLineAsync($"error: {exception.Message}");
    return ExitCodes.Failure;
}

static async Task<int> RunAsync(CommandLine command, string usage, CancellationToken cancellationToken)
{
    var repository = RepositoryLocator.Resolve(command.RepositoryRoot);
    return command.Name switch
    {
        "build-northwind" => await NorthwindBuilder.RunAsync(repository, command.UpdateChecksum, cancellationToken),
        "fetch-chinook" => await ChinookFetcher.RunAsync(repository, command.UpdateChecksum, cancellationToken),
        "seed-aero" => await AeroSeeder.RunAsync(repository, command.UpdateChecksum, cancellationToken),
        "verify-samples" => await SampleVerifier.RunAsync(repository, cancellationToken),
        "precompute" => await LlmPrecomputer.RunAsync(repository, command, cancellationToken),
        "evaluate" => await EvaluationRunner.RunAsync(repository, command, cancellationToken),
        _ => await RunQueryCommandAsync(command, repository, usage, cancellationToken),
    };
}

static async Task<int> RunQueryCommandAsync(CommandLine command, string repository, string usage, CancellationToken cancellationToken) => command.Name switch
{
    "precompute-queries" => await QueryPrecomputer.RunAsync(repository, command, cancellationToken),
    "evaluate-queries" => await QueryEvaluator.RunAsync(repository, command, cancellationToken),
    "record-predictions" => await PredictionRecord.RunAsync(repository, cancellationToken),
    "refresh-fingerprints" => await FingerprintRefresher.RunAsync(repository, command, cancellationToken),
    _ => PrintUsage(usage),
};

static bool IsExpected(Exception exception) =>
    exception is InvalidOperationException or SqliteException or HttpRequestException or IOException or FormatException or Anthropic.Exceptions.AnthropicException;

static int PrintUsage(string usage)
{
    Console.WriteLine(usage);
    return ExitCodes.Usage;
}
