using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Api.Features.Discovery.CleanUpDiscovery;

/// <summary>Runs the regular tidying of every Discovery feature, once an hour.</summary>
/// <remarks>Each feature's part runs on its own, so a failure in one does not hold up the others.</remarks>
internal sealed partial class DiscoveryCleanupService(IServiceScopeFactory scopes,
    ILogger<DiscoveryCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Runs every part once and reports each outcome in the log. Exposed for tests.</summary>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        foreach (var part in scope.ServiceProvider.GetServices<IDiscoveryCleanup>())
        {
            try
            {
                var changed = await part.RunAsync(cancellationToken);
                LogCompleted(logger, part.Name, changed);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // Any failure must be contained: an unhandled exception here would stop the host.
            catch (Exception failure)
#pragma warning restore CA1031
            {
                LogFailed(logger, part.Name, failure.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Discovery cleanup of {Part} changed {Count} rows.")]
    private static partial void LogCompleted(ILogger logger, string part, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Discovery cleanup of {Part} failed with {ExceptionType}. It runs again at the next interval.")]
    private static partial void LogFailed(ILogger logger, string part, string exceptionType);
}
