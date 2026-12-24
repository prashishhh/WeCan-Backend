using WeCan.Application.Features.Plans.KeepPlanTime;

namespace WeCan.Api.Features.Plans.KeepPlanTime;

/// <summary>Reminds of plans that start soon and completes those that are over, every minute.</summary>
/// <remarks>
/// No rule waits for it: the start and end of a plan are compared everywhere, however late this runs. Several servers may
/// run it, and each plan is handled once.
/// </remarks>
internal sealed partial class PlanTimeService(IServiceScopeFactory scopes, ILogger<PlanTimeService> logger)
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

    /// <summary>Handles every plan that is due. Returns false when it failed. Exposed for tests.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<KeepPlanTimeHandler>().HandleAsync(cancellationToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Keeping the time of plans failed with {ExceptionType}. It runs again in a minute.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
