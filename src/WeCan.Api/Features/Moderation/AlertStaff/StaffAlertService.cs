using WeCan.Application.Features.Moderation.StaffAlerts;

namespace WeCan.Api.Features.Moderation.AlertStaff;

/// <summary>Tells the team about urgent and late report cases, every minute.</summary>
/// <remarks>Several servers may run it, and each case is told once.</remarks>
internal sealed partial class StaffAlertService(IServiceScopeFactory scopes, ILogger<StaffAlertService> logger)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Sends every alert that is due. Returns false when it failed. Exposed for tests.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<AlertStaffHandler>().HandleAsync(cancellationToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Alerting the staff failed with {ExceptionType}. It runs again in a minute.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
