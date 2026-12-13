using Ewan.API.Compat.Auth;
using Ewan.API.Compat.Input;
using Ewan.API.Compat.Output;
using Ewan.API.Compat.Throttle;
using Ewan.Application.Features.Products;
using Ewan.Application.Localization;
using Ewan.Application.Storage;
using Mediator;

namespace Ewan.API.Endpoints.Products;

/// <summary>
/// S-035: the provider's own products, <c>/api/provider/own_products</c> (V1) and <c>/api/v2/provider/own_products</c> (V2:
/// verification state in the list, pending revisions for changes to verified products).
/// </summary>
public static class OwnProductEndpoints
{
    public static IEndpointRouteBuilder MapOwnProducts(this IEndpointRouteBuilder routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var api = routes.MapLaravelApi().RequireLaravelAuth();
        foreach (var (prefix, v2) in new[] { ("/api/provider/own_products", false), ("/api/v2/provider/own_products", true) })
        {
            api.MapGet(prefix, (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) => Index(v2, http, mediator, locale, disk, auth));
            api.MapGet(prefix + "/{own_product}", Show);
            api.MapPost(prefix, (HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) => Save(null, v2, http, mediator, locale, disk, auth));
            api.MapMethods(prefix + "/{own_product}", ["PUT", "PATCH"], (string own_product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth) =>
                Save(own_product, v2, http, mediator, locale, disk, auth));
            api.MapDelete(prefix + "/{own_product}", Delete);
        }

        return routes;
    }

    private static async Task<IResult> Index(bool v2, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var input = http.LaravelInput();
        var arrays = new LaravelValidationData(input);
        var page = await mediator.Send(new OwnProductPage(user.Id, v2, input.Get("keyword"), input.Get("code"), arrays.Value("category_ids"), input.Get("verification_status"),
            input.GetString("sorted"), LaravelPaginator.CurrentPage(input.Get("page"))), http.RequestAborted);
        var root = ProviderProductEndpoints.Root(http);
        return new PhpJsonResult(LaravelPaginator.ResourceCollection(
            page.Items.Select(p => (object?)SimpleProduct(page.Data, p, v2, locale.Value, root, disk)).ToList(), page.Total, OwnProductHandlers.PerPage, page.Page,
            PageUrl.Of(http), locale.Value, Php.Obj(("status", "success"), ("message", ""))));
    }

    private static async Task<IResult> Show(string own_product, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var page = await mediator.Send(new FindProduct(own_product, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", Product(page, locale.Value, http, disk)), ("message", "")));
    }

    private static async Task<IResult> Save(string? id, bool v2, HttpContext http, IMediator mediator, RequestLocale locale, IPublicDisk disk, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        var saved = await mediator.Send(new SaveOwnProduct(id, user.Id, new LaravelValidationData(http.LaravelInput()), locale.Value), http.RequestAborted);
        var code = locale.Value;
        switch (saved.Outcome)
        {
            case OwnProductOutcome.Refused:
                return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("message", LaravelTranslator.Default.Get(saved.Message!, code))), StatusCodes.Status422UnprocessableEntity);
            case OwnProductOutcome.Failed:
                return new PhpJsonResult(Php.Obj(("status", "fail"), ("data", null), ("messages", LaravelTranslator.Default.Get("dashboard.messages.something_went_wrong_please_try_again", code))),
                    StatusCodes.Status422UnprocessableEntity);
            case OwnProductOutcome.PendingRevision:
                // Q-03 (QC F213): Laravel's English literal in every language, now translated.
                return new PhpJsonResult(Php.Obj(("status", "error"), ("data", null), ("message", LaravelTranslator.Default.Get("dashboard.verification.pending_changes_first", code)), ("has_pending_update", true), ("requires_action", false)),
                    StatusCodes.Status422UnprocessableEntity);
        }

        var data = Product(saved.Page!, code, http, disk);
        if (v2)
        {
            // G-03 (B8): the status of the product the answer describes (the new revision when one was created).
            data.Set("verification_status", saved.Page!.Items[0].Review.Status);
        }

        if (id is null)
        {
            return new PhpJsonResult(Php.Obj(("status", "success"), ("data", data), ("message", LaravelTranslator.Default.Get("dashboard.messages.success_add", code))));
        }

        if (!v2)
        {
            return new PhpJsonResult(Php.Obj(("status", "success"), ("data", data), ("message", LaravelTranslator.Default.Get("dashboard.messages.success_update", code))));
        }

        if (saved.Outcome == OwnProductOutcome.Saved)
        {
            return new PhpJsonResult(Php.Obj(("status", "success"), ("data", data), ("message", LaravelTranslator.Default.Get("dashboard.verification.changes_approved", code)),
                ("verification_required", false)));
        }

        var changes = Php.Obj();
        foreach (var group in saved.Changes!)
        {
            changes.Set(group.Key, Php.Obj(("label", group.Label), ("fields", Php.List(group.Fields))));
        }

        return new PhpJsonResult(Php.Obj(("status", "success"), ("data", data), ("message", LaravelTranslator.Default.Get("dashboard.verification.changes_submitted_for_verification", code)),
            ("verification_required", true), ("changed_fields", changes)));
    }

    private static async Task<IResult> Delete(string own_product, HttpContext http, IMediator mediator, RequestLocale locale, LaravelAuth auth)
    {
        var user = await auth.RequireUserAsync(http.RequestAborted);
        await mediator.Send(new DeleteOwnProduct(own_product, user.Id), http.RequestAborted);
        return new PhpJsonResult(Php.Obj(("data", null), ("status", "success"), ("message", LaravelTranslator.Default.Get("api.messages.deleted_successfully", locale.Value))));
    }

    private static PhpMap Product(ProductPage page, string locale, HttpContext http, IPublicDisk disk) =>
        ProviderProductEndpoints.CatalogProduct(page.Data, page.Items[0], locale, ProviderProductEndpoints.Root(http), disk);

    /// <summary>
    /// <c>Provider/Product/SimpleProductResource</c> on a product (V1), and its V2 with the verification state and, for a
    /// revision whose original is live, the original.
    /// </summary>
    internal static PhpMap SimpleProduct(CatalogData data, ProductView product, bool v2, string locale, string root, IPublicDisk disk)
    {
        var map = Php.Obj(
            ("id", product.Id),
            ("name", product.Text(locale).Name),
            ("code", product.Code),
            ("media", ProviderProductEndpoints.Media(product.Images, root, disk)),
            ("product_details", ProviderProductEndpoints.HelpDetails(data, product, locale, root, disk)));
        if (!v2)
        {
            return map;
        }

        var review = product.Review;
        map.Set("is_verified", review.Status == "verified");
        map.Set("verification_status", review.Status);
        map.Set("verification_date", review.ReviewedAt is { } reviewed ? Countries.CountryResources.Date(reviewed) : null);
        map.Set("verification_comment", review.Comment);
        map.Set("has_pending_update", product.PendingChildId is not null);
        map.Set("pending_child_id", product.PendingChildId);
        map.Set("is_parent", product.RevisionOfProductId is null);
        map.Set("is_child", product.RevisionOfProductId is not null);
        if (review.Parent is { } parent)
        {
            map.Set("parent", Php.Obj(("id", parent.Id), ("name", parent.Text(locale).Name), ("code", parent.Code), ("verification_status", parent.Status)));
        }

        return map;
    }
}
