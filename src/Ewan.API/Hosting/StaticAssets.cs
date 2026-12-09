using Ewan.Application.Identity;
using Microsoft.Extensions.FileProviders;

namespace Ewan.API.Hosting;

/// <summary>
/// R-05: the files Laravel's nginx served beside PHP. <c>/storage/*</c> is the public disk
/// (<c>{StorageRoot}/public</c>, Laravel's <c>public/storage</c> link) where uploaded images live; <c>/dashboardAssets/*</c>
/// holds the placeholder and order-status images the API's responses link to (copied from Laravel's
/// <c>public/dashboardAssets</c> into <c>wwwroot</c>). Static files are not endpoints, so the route-table gate is unaffected.
/// </summary>
public static class StaticAssets
{
    public static WebApplication UseLaravelStaticFiles(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseStaticFiles();
        if (PublicDiskRoot(app.Configuration) is { } root)
        {
            Directory.CreateDirectory(root);
            app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(root), RequestPath = "/storage" });
        }

        return app;
    }

    /// <summary><c>{StorageRoot}/public</c>, or null when no storage is configured (hosts that serve no uploads).</summary>
    public static string? PublicDiskRoot(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var root = configuration[LaravelIdentityOptions.Section + ":StorageRoot"];
        return string.IsNullOrWhiteSpace(root) ? null : Path.Combine(Path.GetFullPath(root), "public");
    }
}
