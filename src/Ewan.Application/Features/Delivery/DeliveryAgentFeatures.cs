using Ewan.Application.Errors;
using Ewan.Application.Features.Auth;
using Ewan.Application.Features.Common;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Ewan.Domain.Model;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Delivery;

/// <summary>A delivery man as the dashboard prints him, with the number of orders ever assigned to him.</summary>
public sealed record DeliveryAgentView(long Id, string Name, string? PhoneCode, string Phone, bool IsActive, int OrdersCount, DateTime CreatedAtUtc);

/// <summary>One page of delivery men.</summary>
public sealed record DeliveryAgentPage(IReadOnlyList<DeliveryAgentView> Items, long Total, int PerPage, int Page);

/// <summary>F-01 decision 3: keyword over name or phone, optional active flag, newest first, 10 per page.</summary>
public sealed record DeliveryAgentPageQuery(string? Keyword, bool? IsActive, int Page) : IRequest<DeliveryAgentPage>
{
    public const int PerPage = 10;
}

/// <summary>F-01 decision 1: the active delivery men by name (the F-02 assign picker).</summary>
public sealed record ActiveDeliveryAgents : IRequest<IReadOnlyList<DeliveryAgentView>>;

public sealed record FindDeliveryAgent(long Id) : IRequest<DeliveryAgentView>;

/// <summary>Store (<see cref="Id"/> null) or update, validated first (decision 2).</summary>
public sealed record SaveDeliveryAgent(long? Id, IValidationData Input, string Locale) : IRequest<DeliveryAgentView>;

/// <summary>Decision 4: false when the delivery man has history (orders or cash collections).</summary>
public sealed record DestroyDeliveryAgent(long Id) : IRequest<bool>;

public sealed class DeliveryAgentHandlers(IAppDb db) :
    IRequestHandler<DeliveryAgentPageQuery, DeliveryAgentPage>,
    IRequestHandler<ActiveDeliveryAgents, IReadOnlyList<DeliveryAgentView>>,
    IRequestHandler<FindDeliveryAgent, DeliveryAgentView>,
    IRequestHandler<SaveDeliveryAgent, DeliveryAgentView>,
    IRequestHandler<DestroyDeliveryAgent, bool>
{
    public async ValueTask<DeliveryAgentPage> Handle(DeliveryAgentPageQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = db.DeliveryAgents.AsNoTracking();
        if (!string.IsNullOrEmpty(request.Keyword))
        {
            var keyword = request.Keyword;
            query = query.Where(a => a.Name.Contains(keyword) || a.Phone.Contains(keyword));
        }

        if (request.IsActive is { } active)
        {
            query = query.Where(a => a.IsActive == active);
        }

        var total = await query.LongCountAsync(cancellationToken).ConfigureAwait(false);
        var page = query.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
            .Skip((request.Page - 1) * DeliveryAgentPageQuery.PerPage).Take(DeliveryAgentPageQuery.PerPage);
        return new DeliveryAgentPage(await ViewsAsync(page, cancellationToken).ConfigureAwait(false), total, DeliveryAgentPageQuery.PerPage, request.Page);
    }

    public async ValueTask<IReadOnlyList<DeliveryAgentView>> Handle(ActiveDeliveryAgents request, CancellationToken cancellationToken) =>
        await ViewsAsync(db.DeliveryAgents.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Name).ThenBy(a => a.Id), cancellationToken).ConfigureAwait(false);

    public async ValueTask<DeliveryAgentView> Handle(FindDeliveryAgent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await ViewAsync(request.Id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<DeliveryAgentView> Handle(SaveDeliveryAgent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var phoneCode = input.Value("phone_code") is { } code ? PhpInput.Text(code) : null;
        var digits = await PhoneDigits.ByCountryLimitAsync(db, phoneCode, cancellationToken).ConfigureAwait(false);
        var required = request.Id is null ? "required" : "nullable"; // an update keeps absent or null fields as they are
        await LaravelValidator.ValidateAsync(input,
        [
            new("name", $"{required}|string|max:255"),
            new("phone_code", $"{required}|numeric|digits_between:1,5"),
            new("phone", $"{required}|numeric|{digits}|unique"),
            new("is_active", "nullable|boolean"),
        ], request.Locale, cancellationToken,
            unique: async (_, value, _, ct) =>
            {
                var phone = PhpInput.Text(value);
                return !await db.DeliveryAgents.AnyAsync(a => a.Phone == phone && a.Id != request.Id, ct).ConfigureAwait(false);
            }).ConfigureAwait(false);

        DeliveryAgent agent;
        if (request.Id is { } id)
        {
            agent = await db.DeliveryAgents.FirstOrDefaultAsync(a => a.Id == id, cancellationToken).ConfigureAwait(false)
                ?? throw new ModelNotFoundException();
        }
        else
        {
            agent = new DeliveryAgent();
            db.DeliveryAgents.Add(agent);
        }

        Apply(agent, input);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ViewAsync(agent.Id, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(DestroyDeliveryAgent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var agent = await db.DeliveryAgents.FirstOrDefaultAsync(a => a.Id == request.Id, cancellationToken).ConfigureAwait(false)
            ?? throw new ModelNotFoundException();
        var id = agent.Id;
        if (await db.Orders.AnyAsync(o => o.DeliveryAgentId == id, cancellationToken).ConfigureAwait(false)
            || await db.CashCollections.AnyAsync(c => c.DeliveryAgentId == id, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        db.DeliveryAgents.Remove(agent);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>The validated keys applied; an update leaves absent fields as they are.</summary>
    private static void Apply(DeliveryAgent agent, IValidationData input)
    {
        if (input.Value("name") is { } name)
        {
            agent.Name = PhpInput.Text(name);
        }

        if (input.Value("phone_code") is { } code)
        {
            agent.PhoneCode = PhpInput.Text(code);
        }

        if (input.Value("phone") is { } phone)
        {
            agent.Phone = PhpInput.Text(phone);
        }

        if (input.Value("is_active") is { } active)
        {
            agent.IsActive = PhpInput.Truthy(active);
        }
    }

    private async Task<DeliveryAgentView> ViewAsync(long id, CancellationToken cancellationToken) =>
        await db.DeliveryAgents.AsNoTracking().Where(a => a.Id == id).Select(View(db)).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false)
        ?? throw new ModelNotFoundException();

    private async Task<IReadOnlyList<DeliveryAgentView>> ViewsAsync(IQueryable<DeliveryAgent> query, CancellationToken cancellationToken) =>
        await query.Select(View(db)).ToListAsync(cancellationToken).ConfigureAwait(false);

    private static System.Linq.Expressions.Expression<Func<DeliveryAgent, DeliveryAgentView>> View(IAppDb db) =>
        a => new DeliveryAgentView(a.Id, a.Name, a.PhoneCode, a.Phone, a.IsActive, db.Orders.Count(o => o.DeliveryAgentId == a.Id), a.CreatedAt);
}
