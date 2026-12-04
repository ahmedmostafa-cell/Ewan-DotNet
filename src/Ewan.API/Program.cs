using Ewan.API;
using Ewan.API.Compat.Input;
using Ewan.API.Endpoints;
using Ewan.Application;
using Ewan.Domain;
using Ewan.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddDomain()
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddApi();

var app = builder.Build();

// nginx body limit, then Laravel-equivalent input + method override, before routing (design D8).
app.UseMiddleware<RequestSizeLimitMiddleware>();
app.UseMiddleware<LaravelInputMiddleware>();
app.UseRouting();

app.MapHealth();

await app.RunAsync().ConfigureAwait(false);

