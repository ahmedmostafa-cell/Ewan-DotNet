using System.Collections;
using Ewan.Application.Features.Common;
using Ewan.Application.Features.Orders;
using Ewan.Application.Localization;
using Ewan.Application.Persistence;
using Ewan.Application.Validation;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Ewan.Application.Features.Delivery;

/// <summary>
/// F-02 decisions 1–3: assign a batch of orders to an active delivery man (<see cref="Unassign"/> false), or clear the
/// assignment (true). Validated all or nothing; returns the number of orders changed.
/// </summary>
public sealed record AssignOrders(IValidationData Input, bool Unassign, string Locale) : IRequest<int>;

public sealed class DeliveryAssignmentHandlers(IAppDb db, TimeProvider clock) : IRequestHandler<AssignOrders, int>
{
    public const int MaxOrders = 100;

    public async ValueTask<int> Handle(AssignOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var input = request.Input;
        var ids = input.Value("order_ids") is IDictionary list
            ? list.Values.Cast<object?>().Select(v => long.TryParse(PhpInput.Text(v), out var id) ? id : -1).ToList()
            : [];
        var statuses = await db.Orders.AsNoTracking().Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Status, cancellationToken).ConfigureAwait(false);
        var rules = new List<KeyValuePair<string, string>>();
        if (!request.Unassign)
        {
            rules.Add(new("delivery_agent_id", "required|exists"));
        }

        rules.Add(new("order_ids", $"required|array|min:1|max:{MaxOrders}"));
        rules.Add(new("order_ids.*", "required|distinct|exists|custom"));
        await LaravelValidator.ValidateAsync(input, rules, request.Locale, cancellationToken,
            exists: async (attribute, value, _, ct) =>
            {
                var id = long.TryParse(PhpInput.Text(value), out var parsed) ? parsed : -1;
                return attribute == "delivery_agent_id"
                    ? await db.DeliveryAgents.AnyAsync(a => a.Id == id && a.IsActive, ct).ConfigureAwait(false)
                    : statuses.ContainsKey(id);
            },
            custom: (_, value, _) => Task.FromResult(
                statuses.TryGetValue(long.TryParse(PhpInput.Text(value), out var id) ? id : -1, out var status) && !DashboardOrderHandlers.Assignable.Contains(status)
                    ? LaravelTranslator.Default.Get("dashboard.messages.order_cannot_be_assigned", request.Locale)
                    : null)).ConfigureAwait(false);

        long? agentId = request.Unassign ? null : long.Parse(PhpInput.Text(input.Value("delivery_agent_id")), System.Globalization.CultureInfo.InvariantCulture);
        DateTime? at = request.Unassign ? null : clock.GetUtcNow().UtcDateTime;

        // One conditional statement: an order whose status moved on since the check is left as it is and not counted.
        var changed = await db.Orders.Where(o => ids.Contains(o.Id) && DashboardOrderHandlers.Assignable.Contains(o.Status))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.DeliveryAgentId, agentId).SetProperty(o => o.AssignedAt, at), cancellationToken).ConfigureAwait(false);
        return changed;
    }
}
