# Contributing

Thanks for helping. This page lists what a change needs to be merged. [docs/architecture.md](docs/architecture.md)
explains how the code fits together.

## Setup

- .NET SDK pinned in [global.json](global.json) (10.0.x, latest patch)
- Node 22 and npm
- Docker, optional (the image build, `scripts/check-exports.sh`)

```bash
dotnet build TablesToMeaning.slnx
dotnet test --solution TablesToMeaning.slnx
cd web && npm ci && npm run lint && npm test && npm run build
dotnet run --project src/TablesToMeaning.AppHost      # API + Vite dev server
```

Tests run on Microsoft.Testing.Platform. No test calls a model; use the fakes in the test projects.

## What CI checks

Every push and pull request runs, and fails on any of:

- web: `npm run lint` with zero warnings, unit tests with a coverage minimum, the production build (type-check included);
- .NET: build with **warnings as errors** (`AnalysisLevel=latest-recommended`, SonarAnalyzer.CSharp, `.editorconfig`
  rules), sample database checksums, all tests, and a line coverage minimum
  (`python3 tools/ci/coverage-gate.py --min <value> TestResults/coverage.cobertura*.xml`, value in
  [ci.yml](.github/workflows/ci.yml));
- the Docker image build.

Run the same commands locally before opening a pull request.

## Code rules

- **Dependency direction:** `Api → Application → Domain`; `Infrastructure` and `Infrastructure.Semantics` →
  `Application`/`Domain`. Domain references no project and no package. Anything a use case needs from outside is a
  port in `Application/Ports`.
- Nullable reference types are on. Keep methods small (Sonar's cognitive complexity rule is an error), name constants
  instead of magic numbers, and pass a `CancellationToken` through every `async` method.
- New public APIs get XML documentation comments.
- Code, identifiers, commit messages and UI texts are in English. UI texts come from
  [web/src/i18n/en.json](web/src/i18n/en.json), never inline in components. A rule's reason is a code plus parameters;
  its English template lives in `Domain/ReasonTexts.cs` and its UI text in `en.json` (`reason.*`); a test checks that
  both have the same codes and placeholders.
- Every UI text exists in each locale: [web/src/i18n/en.json](web/src/i18n/en.json) and
  [tr.json](web/src/i18n/tr.json) have the same keys and placeholders (a test checks it). Add a key to both; write
  numbers with `formatNumber`, never a fixed locale.
- Errors a user sees come from the server as a code and parameters: add the English template to
  `Application/Errors/UserErrors.cs` and the UI texts as `error.{code}` in both JSON files (a test checks the codes
  match). The problem title stays English for logs and API clients.
- The model never produces RDF, SQL DDL or code: it returns JSON that a schema validates. Data values in prompts are
  marked as data. Changing a prompt changes its version constant, which marks precomputed output as stale.

## Snapshot tests

RDF, Turtle, R2RML and SHACL outputs are pinned with [Verify](https://github.com/VerifyTests/Verify) snapshots in
`tests/TablesToMeaning.Infrastructure.Tests/Snapshots`. When an output changes on purpose, a test fails and writes
a `*.received.*` file next to the `*.verified.*` one. Read the difference, and only if every line of it is intended,
rename the received file to `.verified`. There is no automatic acceptance. Say in the pull request why the output
changed.

## Packages

- NuGet versions are pinned centrally in [Directory.Packages.props](Directory.Packages.props) (transitive pinning on);
  never write a version in a `.csproj`.
- npm dependencies are exact versions (`web/.npmrc` has `save-exact=true`) and `package-lock.json` is committed.
- Open an issue before adding a package, with the reason; prefer what the platform already offers.
- Verify stays at 32.0.1, its last MIT-licensed version.

## Sample databases

`samples/*/db.sqlite` and the vendored sources are pinned by checksum, and `samples/**/source/**` files are never
edited by hand. To change a sample, change the SampleBuilder command that produces it, run it with
`--update-checksum`, and explain why in the pull request. Precomputed model output (`samples/*/precomputed/`) is
regenerated with the scripts in [docs/llm-providers.md](docs/llm-providers.md) by a maintainer, because it costs money.

## Commits and pull requests

- One logical change per pull request, with its tests.
- Commit messages in English, imperative mood, with a short prefix (`feat:`, `fix:`, `docs:`, `test:`, `chore:`).
- Update the relevant document in `docs/` when behaviour or configuration changes.

## Reporting a security problem

Please do not open a public issue. Use GitHub's private vulnerability reporting on this repository.

## License

By contributing you agree that your contribution is licensed under the [Apache License 2.0](LICENSE).
