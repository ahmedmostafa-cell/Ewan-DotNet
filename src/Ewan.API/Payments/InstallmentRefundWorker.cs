using Ewan.Application.Features.Orders;
using Ewan.Infrastructure.Payments;
using Mediator;

namespace Ewan.API.Payments;

/// <summary>F-06 decision 7: sends the requested Tabby and Tamara refunds every <see cref="InstallmentOptions.RefundInterval"/> (zero = off).</summary>
public sealed partial class InstallmentRefundWorker(IServiceScopeFactory scopes, InstallmentOptions options, ILogger<InstallmentRefundWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.RefundInterval <= TimeSpan.Zero)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.RefundInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var refused = await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new SendInstallmentRefunds(), stoppingToken).ConfigureAwait(false);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "The instalment gateways refused {Count} refund(s); staff were notified")]
    private static partial void LogRefused(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The instalment refund run failed")]
    private static partial void LogRunFailed(ILogger logger, Exception exception);
}
