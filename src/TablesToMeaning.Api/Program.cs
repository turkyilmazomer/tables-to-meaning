using System.Text.Json;
using System.Text.Json.Serialization;
using TablesToMeaning.Api;
using TablesToMeaning.Api.Accounts;
using TablesToMeaning.Api.Endpoints;
using TablesToMeaning.Api.Mcp;
using TablesToMeaning.Application;
using TablesToMeaning.Application.Ports;
using TablesToMeaning.Application.Pipeline;
using TablesToMeaning.Application.KnowledgeGraph;
using TablesToMeaning.Application.Suggestions;
using TablesToMeaning.Domain.Guided;
using TablesToMeaning.Infrastructure;
using TablesToMeaning.Infrastructure.Llm;
using TablesToMeaning.Infrastructure.Samples;
using TablesToMeaning.Infrastructure.Semantics;
using TablesToMeaning.Infrastructure.Sessions;
using TablesToMeaning.Infrastructure.Sqlite;
using TablesToMeaning.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

// Do not advertise the server implementation in response headers.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddProblemDetails();

builder.Services.Configure<IngestOptions>(builder.Configuration.GetSection(IngestOptions.SectionName));
var uploadLimit = builder.Configuration.GetSection(IngestOptions.SectionName).Get<IngestOptions>()?.MaxFileBytes ?? new IngestOptions().MaxFileBytes;
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options => options.MultipartBodyLengthLimit = uploadLimit + IngestOptions.BytesPerMegabyte);
builder.Services.Configure<SessionStorageOptions>(builder.Configuration.GetSection(SessionStorageOptions.SectionName));
builder.Services.Configure<SampleOptions>(builder.Configuration.GetSection(SampleOptions.SectionName));
builder.Services.Configure<LlmOptions>(builder.Configuration.GetSection(LlmOptions.SectionName));
builder.Services.Configure<QueryQuotaSettings>(builder.Configuration.GetSection(QueryQuotaSettings.SectionName));

builder.AddSecurity();
builder.AddAgentMcp();
builder.AddAccounts();
builder.Services.PostConfigure<SampleOptions>(options =>
    options.Path = Path.GetFullPath(options.Path, builder.Environment.ContentRootPath));

var baseIri = builder.Configuration["Ontology:BaseIri"] ?? PipelineSettings.DefaultBaseIri;
var policySection = builder.Configuration.GetSection("Suggestions");
var stepPolicies = policySection.GetSection("Steps").GetChildren()
    .Where(child => Enum.TryParse<GuidedStepKind>(child.Key, out _) && Enum.TryParse<StepPolicy>(child.Value, out _))
    .ToDictionary(child => Enum.Parse<GuidedStepKind>(child.Key), child => Enum.Parse<StepPolicy>(child.Value!));
var threshold = policySection.GetValue("ConfidenceThreshold", SuggestionPolicySettings.DefaultThreshold);
var knowledgeGraph = new KnowledgeGraphSettings(
    builder.Configuration.GetValue("KnowledgeGraph:MaxTriples", KnowledgeGraphSettings.DefaultMaxTriples),
    TimeSpan.FromSeconds(builder.Configuration.GetValue("KnowledgeGraph:QueryTimeoutSeconds", KnowledgeGraphSettings.DefaultQueryTimeoutSeconds)));
var guard = new SqlGuardSettings(
    TimeSpan.FromSeconds(builder.Configuration.GetValue("SqlGuard:TimeoutSeconds", SqlGuardSettings.DefaultTimeoutSeconds)),
    builder.Configuration.GetValue("SqlGuard:MaxRows", SqlGuardSettings.DefaultMaxRows));
builder.Services.AddApplication(new PipelineSettings(baseIri), new SuggestionPolicySettings(threshold, stepPolicies), knowledgeGraph, guard);
builder.Services.AddInfrastructure();
builder.Services.AddSemantics();

var app = builder.Build();

app.UseSecurity();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAccounts();
app.MapAgentMcp();

app.MapDefaultEndpoints();
app.MapSampleEndpoints();
app.MapSessionEndpoints();
app.MapGuidedEndpoints();
app.MapLlmEndpoints();
app.MapKnowledgeGraphEndpoints();
app.MapQueryEndpoints();
app.MapExportEndpoints();
app.MapAgentEndpoints();
app.MapUsageEndpoints();
app.MapAccountEndpoints();
app.MapExampleEndpoints();
app.MapApiFallback();
app.MapFallbackToFile("index.html");

await app.RunAsync();
