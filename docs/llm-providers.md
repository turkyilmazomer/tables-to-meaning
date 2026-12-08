# AI providers

Tables to Meaning works without any AI provider. The bundled samples ship with precomputed suggestions
(`samples/<id>/precomputed/`), so the Explore path never calls a model. A provider is only needed to generate
suggestions for a session yourself (the "Generate AI suggestions" button) or to precompute sample suggestions.

The model never writes Turtle, SQL or code. It returns JSON that matches a fixed schema; the server validates every
answer, asks the model to repair problems (up to two follow-ups), drops what is still invalid, and accepts a proposed
reference only when at least 95% of the column's values exist in the target key.

## What is sent

Open **AI suggestions → Preview what is sent** in the app to see the exact messages before anything leaves the
server. For each table the message contains its columns and types, row and distinct counts, null ratios, its
references, the tables that reference it, connected tables, and the names and keys of the other tables.

- **Full** (default) also sends a value pattern, min/max and up to five frequent values per column, inside `<data>`
  elements that the model is told to treat as data, never as instructions.
- **Schema only** sends no values, no patterns and no min/max.

## Configuration

Settings live in the `Llm` section of `src/TablesToMeaning.Api/appsettings.json` and can be overridden with
environment variables (`Llm__Provider`, `Llm__Model`, and so on).

| Setting | Default | Meaning |
|---|---|---|
| `Provider` | `None` | `None`, `Anthropic`, `OpenAICompatible` or `Ollama` |
| `Model` | `claude-sonnet-5-5` | Default model id for the provider |
| `Effort` | `medium` | Claude only: `low`, `medium`, `high`, `xhigh`, `max` |
| `Endpoint` | provider default | Base URL for `OpenAICompatible` and `Ollama` |
| `ApiKeyEnvironmentVariable` | `OPENAI_API_KEY` | Where the `OpenAICompatible` key is read from |
| `InputPricePerMillion`, `OutputPricePerMillion` | known Claude price | USD per million tokens of the default model, used for the cost estimate in the preview (0 when unknown) |

With `Provider: None` the server generates no AI suggestions; the samples still show their stored ones. The app's
interface never asks a user for a key: questions of your own go through your AI assistant over MCP. (For scripts, the
API still accepts a Claude key in the `X-Llm-Api-Key` header of one request; it is used for that request only and never
stored or logged.)

### Claude (Anthropic)

```bash
ant auth login            # or: export ANTHROPIC_API_KEY=...
export Llm__Provider=Anthropic
dotnet run --project src/TablesToMeaning.AppHost
```

Requests use structured JSON output, the configured effort and server-side fallback. If the requested model is
unavailable, another model may answer; the model that actually answered is recorded with each table's suggestions and
shown in the app.

The default is `claude-sonnet-5-5` ($2 / $10 per million input / output tokens). The AI panel also offers
`claude-opus-5-5` ($4 / $20), both with the server's provider and with a key the user brings. On the bundled samples
Opus was 2 points better, below the 5-point margin that would justify twice the price; see `docs/evaluation.md`.
The bundled precomputed suggestions were generated with Opus.

### Ollama (free, local)

[Ollama](https://ollama.com) runs open models on your machine. Nothing leaves your computer and there is no cost.
Use a model that handles structured (JSON-schema) output well, for example `qwen3:8b` or `llama3.1:8b`.

```bash
ollama serve                      # if it is not already running
ollama pull qwen3:8b
export Llm__Provider=Ollama
export Llm__Model=qwen3:8b
# export Llm__Endpoint=http://localhost:11434   # the default
dotnet run --project src/TablesToMeaning.AppHost
```

With Docker Compose the API runs in a container, so point it at the host:
`Llm__Endpoint=http://host.docker.internal:11434`.

A local 8B model generates roughly 20 tokens per second, so one table can take a minute or two; requests to Ollama
time out after 15 minutes. Small local models make more mistakes. Invalid parts are dropped and the rules cover those items, so expect fewer AI
suggestions rather than wrong ones.

### OpenAI-compatible endpoints

Any server that implements the OpenAI Chat Completions API with JSON-schema response formats (for example vLLM, LM
Studio or a hosted gateway):

```bash
export Llm__Provider=OpenAICompatible
export Llm__Endpoint=http://localhost:1234/v1
export Llm__Model=<model id>
export OPENAI_API_KEY=<key>       # or set Llm__ApiKeyEnvironmentVariable to another variable name
```

## Precomputing sample suggestions

Maintainers regenerate the bundled suggestions when the prompt version (`PromptBuilder.Version`) or a sample database
changes; the app ignores stale files.

```bash
export ANTHROPIC_API_KEY=...      # in your own terminal
scripts/precompute-all.sh         # all nine runs: Opus full and schema-only, Sonnet full, for every sample
dotnet run --project tools/TablesToMeaning.SampleBuilder -- evaluate
```

`scripts/precompute-all.sh` stops at once when `ANTHROPIC_API_KEY` is not set, passes `--max-cost` to every run,
prints the actual cost after each run, refuses to start a run that could take the total above `BUDGET_USD` (default
5), and skips runs whose output already exists (`FORCE=1` reruns them). Single runs:

```bash
ant auth login            # or: export ANTHROPIC_API_KEY=...
dotnet run --project tools/TablesToMeaning.SampleBuilder -- precompute --sample aero --data-policy full
dotnet run --project tools/TablesToMeaning.SampleBuilder -- precompute --sample aero --data-policy schema-only
dotnet run --project tools/TablesToMeaning.SampleBuilder -- precompute --sample aero --model claude-sonnet-5-5   # evaluation only
```

`precompute` prints a cost estimate first and stops if it is above `--max-cost` (default 5 USD).

The local-model functional check in `docs/evaluation.md` comes from Ollama and costs nothing:

```bash
dotnet run --project tools/TablesToMeaning.SampleBuilder -- precompute --sample aero --provider ollama --model qwen3:8b
```

It is stored as `precomputed/evaluation/llm-full.local.json`; the model that answered is recorded inside the file.

## Tests and CI never call a model

Tests replace the client with a fake. Real clients refuse to start when `CI=true` unless `OP_ALLOW_REAL_LLM=1` is
set, and the CI workflow never sets it. The default configuration is `Provider: None`.
