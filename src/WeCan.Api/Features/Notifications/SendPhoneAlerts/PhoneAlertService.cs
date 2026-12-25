using WeCan.Application.Features.Notifications.SendPhoneAlerts;

namespace WeCan.Api.Features.Notifications.SendPhoneAlerts;

/// <summary>Sends waiting alerts to phones every two seconds, while a push service is configured.</summary>
/// <remarks>
/// The alerts are kept in the database until they are settled, so a restart or an outage only delays them. Several
/// servers may run this, and each alert is taken by one of them.
/// </remarks>
internal sealed partial class PhoneAlertService(IServiceScopeFactory scopes,
    ILogger<PhoneAlertService> logger) : BackgroundService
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

    /// <summary>Sends every alert that is due. Returns false when it failed. Exposed for tests.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SendPhoneAlertsHandler>().HandleAsync(cancellationToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sending phone alerts failed with {ExceptionType}. They are kept and tried again.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
