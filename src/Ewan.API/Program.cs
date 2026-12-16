using Ewan.API;
using Ewan.API.Compat.Errors;
using Ewan.API.Compat.Http;
using Ewan.API.Compat.Input;
using Ewan.API.Endpoints;
using Ewan.API.Endpoints.Account;
using Ewan.API.Endpoints.Accounting;
using Ewan.API.Endpoints.Auth;
using Ewan.API.Endpoints.Carts;
using Ewan.API.Endpoints.Categories;
using Ewan.API.Endpoints.Cities;
using Ewan.API.Endpoints.ColorsSizes;
using Ewan.API.Endpoints.Content;
using Ewan.API.Endpoints.Countries;
using Ewan.API.Endpoints.Coupons;
using Ewan.API.Endpoints.Delivery;
using Ewan.API.Endpoints.Districts;
using Ewan.API.Endpoints.Features;
using Ewan.API.Endpoints.Help;
using Ewan.API.Endpoints.Home;
using Ewan.API.Endpoints.Notifications;
using Ewan.API.Endpoints.Orders;
using Ewan.API.Endpoints.People;
using Ewan.API.Endpoints.Products;
using Ewan.API.Endpoints.RateTitles;
using Ewan.API.Endpoints.Ratings;
using Ewan.API.Endpoints.RejectReasons;
using Ewan.API.Endpoints.Sliders;
using Ewan.API.Endpoints.Staff;
using Ewan.API.Endpoints.Wallets;
using Ewan.API.Endpoints.Web;
using Ewan.API.Hosting;
using Ewan.Application;
using Ewan.Domain;
using Ewan.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddDomain()
    .AddApplication()
    .AddInfrastructure(builder.Configuration)
    .AddApi();

// Q-05 (E5): codes shown in answers everywhere but Production unless configured; a fixed development code never in Production.
var otp = builder.Configuration.GetSection(Ewan.Application.Identity.OtpOptions.Section);
var production = builder.Environment.IsProduction();
builder.Services.AddHostedService<Ewan.API.Payments.InstallmentRefundWorker>();
builder.Services.AddSingleton(new Ewan.Application.Identity.OtpOptions
{
    ExposeCodes = bool.TryParse(otp["ExposeCodes"], out var expose) ? expose : !production,
    FixedCode = !production && long.TryParse(otp["FixedCode"], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var fixedCode)
        ? fixedCode : null,
});

var app = builder.Build();

// R-05: `dotnet Ewan.API.dll migrate|ready` runs a one-shot deployment command instead of the web host;
// G-09: `import-storage <zip path or URL>` unpacks an uploads archive into the public disk.
if (HostCommands.Parse(args) is { } command)
{
    Environment.ExitCode = command == HostCommands.ImportStorage
        ? await StorageImport.RunAsync(args.ElementAtOrDefault(1), app.Configuration, null, Console.Out, CancellationToken.None).ConfigureAwait(false)
        : await HostCommands.RunAsync(command, app.Services, app.Configuration, Console.Out, CancellationToken.None).ConfigureAwait(false);
    return;
}


// Laravel's request path (design D8/D9/D12): nginx body limit; HandleCors headers on every api/* response;
// Handler::render around everything below; input + method override; CORS preflight; setLocale; routing with
// Laravel's 404 / case-sensitive / wrong-verb outcomes.
// R-05: files nginx served beside PHP (uploads on the public disk, dashboardAssets placeholders) come first, as nginx did.
app.UseLaravelStaticFiles();
app.UseMiddleware<RequestSizeLimitMiddleware>();
app.UseMiddleware<LaravelCorsMiddleware>();
app.UseMiddleware<LaravelExceptionMiddleware>();
app.UseMiddleware<LaravelInputMiddleware>();
app.UseMiddleware<LaravelPreflightMiddleware>();
app.UseMiddleware<LaravelLocaleMiddleware>();
app.UseRouting();
app.UseMiddleware<LaravelRouteMatchMiddleware>();

app.MapHealth();
app.MapCountries();
app.MapCities();
app.MapDistricts();
app.MapContent();
app.MapSliders();
app.MapHelp();
app.MapCategories();
app.MapColorsAndSizes();
app.MapFeatures();
app.MapRateTitles();
app.MapRejectReasons();
app.MapClientAuth();
app.MapClientAccount();
app.MapProviderAuth();
app.MapProviderAccount();
app.MapStaff();
app.MapAccess();
app.MapPermissionCatalog();
app.MapDashboardPeople();
app.MapProviderProducts();
app.MapClientCatalog();
app.MapCarts();
app.MapCoupons();
app.MapClientOrders();
app.MapInstallments();
app.MapProviderOrders();
app.MapDashboardOrders();
app.MapReturns();
app.MapRatings();
app.MapWallets();
app.MapWithdrawals();
app.MapDeliveryAgents();
app.MapVendorStatements();
app.MapCashCollections();
app.MapNotifications();
app.MapDashboardNotifications();
app.MapHome();
app.MapWebRoutes();
app.MapOwnProducts();
app.MapDashboardProducts();

await app.RunAsync().ConfigureAwait(false);

