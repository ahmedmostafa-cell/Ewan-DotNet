using System.Net;
using System.Text.Json.Nodes;
using Ewan.Application.Features.Content;
using Ewan.Application.Storage;
using Ewan.Domain.Model;
using Ewan.IntegrationTests.Countries;
using Ewan.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Ewan.IntegrationTests.Content;

/// <summary>S-019: a file that cannot be deleted after the write is logged, never fails the request.</summary>
[Trait("Category", "S019")]
[Collection(SeededDatabaseGroup.Name)]
public sealed class ContentImageCleanupTests(CountriesApiFixture api) : IClassFixture<CountriesApiFixture>
{
    [Fact]
    public async Task Failed_deletes_are_logged_and_the_block_is_still_removed()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var enabled in new[] { true, false })
        {
            var token = await api.TokenForAsync(u => u.Email == "superadmin@ewan.test");
            var created = await api.SendFormAsync(HttpMethod.Post, "/api/dashboard/privacy", token, [("ar[title]", "خ"), ("en[title]", "P")], "en[image]");
            var id = created.Body["data"]!["id"]!.GetValue<long>();
            using var scope = api.Factory.Services.CreateScope();
            var logger = new CountingLogger(enabled);
            await using var db = api.CreateContext();
            var handlers = new ContentHandlers(db, scope.ServiceProvider.GetRequiredService<LaravelUploads>(),
                new UndeletableDisk(scope.ServiceProvider.GetRequiredService<IPublicDisk>()), logger);

            await handlers.Handle(new DestroyContent(ContentKind.Privacy, id), ct);

            (await db.ContentBlocks.AnyAsync(b => b.Id == id, ct)).Should().BeFalse();
            logger.Warnings.Should().Be(enabled ? 1 : 0);
        }
    }

    private sealed class UndeletableDisk(IPublicDisk inner) : IPublicDisk
    {
        public void Put(string path, byte[] contents) => inner.Put(path, contents);

        public bool Exists(string path) => inner.Exists(path);

        public byte[]? Read(string path) => inner.Read(path);

        public bool Delete(string path) => throw new IOException("locked");

        public string Url(string path, string requestRoot) => inner.Url(path, requestRoot);
    }

    private sealed class CountingLogger(bool enabled) : ILogger<ContentHandlers>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => enabled;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Warnings += logLevel == LogLevel.Warning ? 1 : 0;
    }
}
