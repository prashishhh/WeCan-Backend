using WeCan.Application.Features.Notifications.DispatchEvents;

namespace WeCan.Api.Features.Notifications.DispatchEvents;

/// <summary>Turns waiting events into notifications every two seconds.</summary>
/// <remarks>
/// The events are kept in the database until they are handled, so a restart or an outage only delays them. Several
/// servers may run this: one at a time does the work.
/// </remarks>
internal sealed partial class NotificationDispatchService(IServiceScopeFactory scopes,
    ILogger<NotificationDispatchService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    /// <summary>The longest pause while the database fails, so an outage is not made worse by constant retries.</summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pause = Interval;
        while (!stoppingToken.IsCancellationRequested)
        {
            pause = await RunOnceAsync(stoppingToken)
                ? Interval
                : TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, LongestPause.Ticks));
            await Task.Delay(pause, stoppingToken);
        }
    }

    /// <summary>Handles every waiting event. Returns false when it failed. Exposed for tests.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<DispatchEventsHandler>().HandleAsync(cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Any failure must be contained: an unhandled exception here would stop the host.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            LogFailed(logger, failure.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending notifications failed with {ExceptionType}. The events are kept and tried again.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
