using Ewan.Application.Features.Orders;
using Ewan.Infrastructure.Payments;
using Mediator;

namespace Ewan.API.Payments;

/// <summary>F-06 decision 7: sends the requested Tabby refunds every <see cref="TabbyOptions.RefundInterval"/> (zero = off).</summary>
public sealed partial class TabbyRefundWorker(IServiceScopeFactory scopes, TabbyOptions options, ILogger<TabbyRefundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.RefundInterval <= TimeSpan.Zero || string.IsNullOrWhiteSpace(options.SecretKey))
        {
            return;
        }

        using var timer = new PeriodicTimer(options.RefundInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var refused = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new SendTabbyRefunds(), stoppingToken).ConfigureAwait(false);
                if (refused > 0)
                {
                    LogRefused(logger, refused);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                LogRunFailed(logger, e);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Tabby refused {Count} refund(s); staff were notified")]
    private static partial void LogRefused(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The Tabby refund run failed")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);
}
