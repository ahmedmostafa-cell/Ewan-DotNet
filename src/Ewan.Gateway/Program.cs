var builder = WebApplication.CreateBuilder(args);

// Routes and clusters come from configuration; S-001 ships none (spec FR-009). S-013 adds switch units.
builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.MapReverseProxy();

await app.RunAsync().ConfigureAwait(false);

