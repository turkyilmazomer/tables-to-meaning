# Tables to Meaning

English · [Türkçe](README.tr.md)

**Build an ontology from your own database and see how an AI agent uses it.**

Tables to Meaning teaches, step by step and by doing, how an ontology is built from a SQL database and how an AI agent
uses it to answer questions with real SQL.

Pick a sample database (or upload your own SQLite file) and go through six steps. At each step you decide first; then
you see what the system suggests and why: the rule that fired, its evidence, and where an AI model was involved, its
confidence and rationale. At the end you pick ready-made questions, or ask your own through your AI assistant over MCP,
and see the same question answered with and without the ontology.

**Live demo:** https://ontology.omerturkyilmaz.com

![Step 5 on the synthetic airline sample: the question, the path the agent's query used in the ontology graph, the SQL and its result](docs/images/guided-flow.png)

## The six steps

| # | Step | You decide | You learn |
|---|---|---|---|
| 1 | Classify tables | Is this table a concept, a link between two concepts, or a list of values? | Classes vs relationships |
| 2 | Name concepts | What is `InvoiceLine` really? Label, description, synonyms | Business vocabulary |
| 3 | Define relationships | Name, direction, characteristics (transitive, inverse, functional) | Object properties, reasoning |
| 4 | Define metrics | How exactly is "revenue" calculated? Certify the definition | Semantic layer, certified definitions |
| 5 | Ask questions | The agent answers with the ontology; the same question is asked without it | What the ontology is worth |
| 6 | Break it | Approve a wrong definition on purpose and watch the answer change | Why human approval matters |

**Auto mode** completes steps 1–4 in one click: in Explore with the walkthrough's answers (so the ready-made answers match your ontology), in Build with the suggestions. After step 3 the app builds a knowledge graph from your data:
an R2RML mapping, the materialized triples, rule-based inferences you can ask "Why?" about, and a SHACL quality report.

## Two paths

- **Explore** three bundled databases with an annotated walkthrough: Northwind, Chinook, and a synthetic airline
  database with cryptic column names (`FLT_NO`, `DEP_STN`) and no declared foreign keys. Explore never calls a model:
  AI suggestions and answers to the ready-made questions are precomputed and replayed against your session.
- **Build** with your own SQLite file (up to 20 MB, 100 tables, 2 million rows). Same steps, with the rules' reasons
  instead of walkthrough notes. Export the result as Turtle, RDF/XML (OWL) or JSON-LD, plus the R2RML mapping and the
  SHACL shapes; choose the base IRI and whether to keep provenance annotations. The OWL exports pass ROBOT's OWL 2 DL
  profile check and open in Protégé ([how it is checked](docs/operations.md#export-check)).

## Layers: NVIDIA Auto Ontology, Wren AI and Apache Ossie

Your ontology also exports as an [Apache Ossie](https://ossie.apache.org/) (incubating) model, the format
[NVIDIA Auto Ontology](https://github.com/NVIDIA/auto-ontology) imports, and as a [Wren AI](https://github.com/Canner/WrenAI)
model. The [layers page](https://ontology.omerturkyilmaz.com/layers) puts the raw schema, the OWL ontology and these
files side by side and shows what each keeps of every concept, relationship and metric: chains and classes by value
survive only in OWL, while calculated metrics survive in the others. [How it works and how to load the files](docs/layers.md).

## Languages

The interface is in English and Turkish: it follows the browser's language, and the switch in the header remembers a
choice. The samples' walkthrough notes, step intros, ready-made questions and descriptions are shown in Turkish too.
The model's own texts (the reasons of AI suggestions, the English question a ready-made answer was prepared with) stay
in English, and the app says so.

<a id="install"></a>

## Install

Every release is published as a Docker image for Intel/AMD and Apple Silicon/ARM computers:
`ghcr.io/turkyilmazomer/tables-to-meaning`. If you only want to try it, the [live demo](https://ontology.omerturkyilmaz.com)
needs no installation.

```bash
docker run --rm -p 8080:8080 ghcr.io/turkyilmazomer/tables-to-meaning:2
# open http://localhost:8080
```

`:2` is the newest 2.x release; use `:2.0.0` to pin one version or `:latest` for the newest. Sessions are kept inside
the container and disappear when it stops; to keep them, add `-v ttm-sessions:/data -e Sessions__Root=/data/sessions`.

### Step by step, without developer tools

1. **Install Docker Desktop** from [docker.com/products/docker-desktop](https://www.docker.com/products/docker-desktop/)
   (free for personal use) and start it. Wait until it says the engine is running.
2. **Open a terminal.** On a Mac: press Cmd+Space, type *Terminal*, press Enter. On Windows: open the Start menu, type
   *PowerShell*, press Enter.
3. **Paste this line** and press Enter. The first time it downloads about 130 MB.

   ```bash
   docker run --rm -p 8080:8080 ghcr.io/turkyilmazomer/tables-to-meaning:2
   ```

4. **Open http://localhost:8080** in your browser when the terminal shows `Now listening on: http://[::]:8080`.
5. **Pick a sample** and follow the steps. No API key is needed anywhere in the app. Ask your own questions with
   your AI assistant over MCP (see [Ask your AI assistant](#ask-your-ai-assistant)).
6. **To stop**, go back to the terminal and press Ctrl+C. **To update** later, run
   `docker pull ghcr.io/turkyilmazomer/tables-to-meaning:2` and start it again.

If port 8080 is taken, change the first number: `-p 9090:8080`, then open http://localhost:9090.

### Run from source

With Docker Compose (builds the image from this repository):

```bash
docker compose up --build
# open http://localhost:8080
```

For development (.NET 10 SDK and Node 22):

```bash
dotnet run --project src/TablesToMeaning.AppHost     # API + Vite dev server, with the Aspire dashboard
```

The app asks for no API key: the ready-made questions are precomputed, and questions of your own go through your AI
assistant over MCP. To have the server generate AI suggestions on uploaded databases, its operator configures a
provider: see [docs/llm-providers.md](docs/llm-providers.md) (Claude, a local model through Ollama, or any
OpenAI-compatible endpoint).

<a id="ask-your-ai-assistant"></a>
<a id="ask-with-your-own-agent"></a>

## Ask your AI assistant (MCP)

Connect your own AI assistant to the app as a remote MCP server (a *connector*) and ask your questions there: the
assistant reads the ontology through the app's tools, writes one SELECT, and the app's SQL guard runs it. No API key is
entered anywhere and no sign-in is needed; your assistant's own account pays for its thinking. Every query appears live
in the app.

**Address:** `https://ontology.omerturkyilmaz.com/mcp` (your own Docker install: `http://localhost:8080/mcp`).

**Your own ontology or database, in three steps:**

1. Add the address above to your assistant (table below).
2. In the app, finish step 3 (relationships), or let the assistant build it (below). The **Ask your AI assistant** line
   at the top of the steps panel opens the panel on the right, where you click *Create a connection code*.
3. Click *Copy the message*, paste it into your assistant and finish it with your question. The message reads
   *"Connect to Tables to Meaning with this connection code: … Then answer this question about the database: …"*.
   The assistant's queries appear in step 5 as they run.

The code works for that one database only: it reads and queries, and makes decisions in steps 1 to 4 only if you
allow building (below). It is shown once, ends with the session (24 hours) and can be revoked with *Revoke*.

**Let your assistant build the ontology:** the **Ask your AI assistant** line is there from step 1. Create the code with
*Let the assistant make decisions* on, paste the ready message, and the assistant goes through steps 1 to 4 with the
build tools while you watch every decision live in the app and can change any of them. Its decisions are marked as the
assistant's and are not scored. Details: [docs/mcp.md](docs/mcp.md#building-the-ontology-through-mcp).

**Try it with a sample** (no code needed): *"With Tables to Meaning, open the chinook sample and tell me which three
genres brought in the most revenue."* The assistant calls `open_sample`, `get_ontology`, `find_paths` and `run_query`,
and gives you a link where you can watch its queries live, with the path it used in the ontology graph.

### Which assistants can connect

Only assistants whose official documentation says they can add a remote MCP server by URL are listed (checked
7 December 2026). The connectors of the chat assistants reach the server from their own cloud, so they need the public
address, not `localhost`.

| Assistant | Plans | How to add it |
|---|---|---|
| **Claude** (claude.ai, Claude Desktop and mobile) | Every plan; Free: one custom connector. On Team and Enterprise an Owner adds it to the organization first. | Settings → Connectors → **Add custom connector**, name *Tables to Meaning*, the address above, no authentication. [Anthropic](https://support.claude.com/en/articles/11175166-get-started-with-custom-connectors-using-remote-mcp) |
| **ChatGPT** | Business, Enterprise and Edu (full MCP, web); Pro (custom MCP servers with read and fetch only: asking works, building through the assistant does not). Plus and Free are not listed. | In developer mode: Settings → Plugins → add an MCP server (*Create as a plugin*) with the address above, no authentication. [OpenAI help](https://help.openai.com/en/articles/12584461-developer-mode-and-mcp-apps-in-chatgpt), [developer guide](https://developers.openai.com/api/docs/guides/developer-mode) |
| **Gemini app** | Personal Google Account, 18 or older, in the US, with Gemini history on; not work or school accounts. | Gemini on the web → Connected apps → add a custom app by its MCP URL; it then works in the web and mobile apps. Google's page does not say whether servers without authentication are supported. [Google](https://support.google.com/gemini/answer/17209137) |
| **Mistral Le Chat** | Every plan; only an admin adds custom connectors (on Free, Pro and Student you are the admin). | Connectors → add an MCP connector with the address above, authentication *None*. [Mistral](https://docs.mistral.ai/le-chat/knowledge-integrations/connectors/mcp-connectors) |
| **Microsoft Copilot Studio** | Business licence. | In an agent, add a Model Context Protocol tool with the address above, authentication *None*. [Microsoft](https://learn.microsoft.com/en-us/microsoft-copilot-studio/mcp-add-existing-server-to-agent) |
| **VS Code** | Any (Copilot Chat agent mode). | One click: *Install in VS Code* in the box in the app. Or: command palette → *MCP: Add Server…* → HTTP, or add to your `mcp.json`: `{"servers": {"tables-to-meaning": {"type": "http", "url": "https://ontology.omerturkyilmaz.com/mcp"}}}`. |
| **Cursor** | Any. | One click: *Install in Cursor* in the box. Or: Settings → MCP → *Add new MCP server*, or add to `~/.cursor/mcp.json`: `{"mcpServers": {"tables-to-meaning": {"url": "https://ontology.omerturkyilmaz.com/mcp"}}}`. |
| **Claude Code** | Any. | `claude mcp add --transport http tables-to-meaning https://ontology.omerturkyilmaz.com/mcp` |

Every query runs read-only through the guard (one statement, 2 seconds, 500 rows; the assistant receives up to 50).
Only the build tools change decisions, and only with a code that allows building. Details, limits and what each tool returns:
[docs/mcp.md](docs/mcp.md).

## What goes to an AI model, and what does not

- The model never writes RDF, SQL DDL or code. It returns JSON proposals that are validated against a schema; the
  server builds every artifact itself.
- Before anything is sent, the app shows what will be sent. A schema-only mode sends no sample values.
- Generated SQL runs on a read-only copy of your database through a guard: reads only, one statement, 2-second
  timeout, 500 rows.
- Uploaded databases stay in their session's folder and are deleted after 24 hours. Nothing is shared between
  sessions.
- The server keeps only anonymous daily counts (sessions per sample, agent conversations and queries, the kind of agent
  client); no addresses, ids, questions or data ([details](docs/operations.md#usage-counts)).

## Does the ontology help?

Measured on the three samples with Claude Sonnet 5.5, each question answered once with the ontology and once with the
schema only. On the clean schemas (Chinook, Northwind) both conditions gave the same result on all 20 questions. On
the cryptic airline schema the ontology won three questions and lost none: all three are about punctuality, where
"on time" is a business convention (less than 15 minutes late) that only the certified metric states. Outside the
ontology, the ontology condition refused all three out-of-scope questions; schema-only wrote a query for each. The full, single-run results and
the predictions written before the run are in [docs/query-evaluation.md](docs/query-evaluation.md).

## How it differs from Microsoft's Ontology Playground

[Microsoft's Ontology Playground](https://microsoft.github.io/Ontology-Playground/) is a static learning tool for
ontologies and Microsoft Fabric IQ: you start from a catalogue of ready-made ontologies or templates, edit them in a
visual designer, and see how natural-language questions map to the ontology's entities and relationships. It is a good
place to learn ontology modelling itself, and the two tools complement each other.

This project starts from data instead:

- **It derives the ontology from your own database.** Tables, columns, foreign keys and profiled values become
  concepts, attributes and relationships, with the evidence for every suggestion, and you decide each one.
- **It shows an agent writing real SQL.** Questions are answered by queries that run on your database through a
  read-only guard, and the trace shows which ontology elements and paths each query used.
- **It measures when the ontology makes a difference.** Every question is also answered with the schema only, and the
  results are compared with gold queries and with predictions written before the run.

## Documentation

| Document | About |
|---|---|
| [docs/mcp.md](docs/mcp.md) | Ask your AI assistant: the MCP tools, security and limits ([Türkçe](docs/mcp.tr.md)) |
| [docs/how-it-works.md](docs/how-it-works.md) | What happens behind each step, with diagrams ([Türkçe](docs/how-it-works.tr.md)) |
| [docs/architecture.md](docs/architecture.md) | How the code is organised and how a session flows through it |
| [docs/operations.md](docs/operations.md) | Configuration, hosting (Docker, Railway), ontology IRIs, load and export checks |
| [docs/layers.md](docs/layers.md) | Exports for NVIDIA Auto Ontology, Wren AI and Apache Ossie, and what each keeps |
| [docs/llm-providers.md](docs/llm-providers.md) | Model providers, what is sent, precomputing sample suggestions |
| [docs/knowledge-graph.md](docs/knowledge-graph.md) | Metrics, mapping, reasoning rules, SHACL |
| [docs/querying.md](docs/querying.md) | Questions, ablation, Break it, quotas |
| [docs/evaluation.md](docs/evaluation.md) | How the AI suggestions were evaluated |
| [docs/query-evaluation.md](docs/query-evaluation.md) | Query ablation results |
| [samples/README.md](samples/README.md) | Sample databases, their sources and licenses |

## Built with

.NET 10 and ASP.NET Core, [dotNetRdf](https://dotnetrdf.org/) (RDF, SPARQL, SHACL), Microsoft.Data.Sqlite, React,
Vite, TypeScript and [Cytoscape.js](https://js.cytoscape.org/) with ELK layouts.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[Apache License 2.0](LICENSE). The bundled sample databases keep their own licenses (MIT for Northwind and Chinook);
see [samples/README.md](samples/README.md).
