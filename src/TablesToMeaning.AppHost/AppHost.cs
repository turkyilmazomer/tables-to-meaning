var builder = DistributedApplication.CreateBuilder(args);

var api = builder.AddDotnetProject("api", "../TablesToMeaning.Api/TablesToMeaning.Api.csproj")
    .WithHttpHealthCheck("/health");

builder.AddViteApp("web", "../../web")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();
