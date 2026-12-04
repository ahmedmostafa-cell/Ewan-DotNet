using Ewan.API;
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

app.MapHealth();

await app.RunAsync().ConfigureAwait(false);

