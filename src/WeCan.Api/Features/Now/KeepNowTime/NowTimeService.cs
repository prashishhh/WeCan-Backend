using WeCan.Application.Features.Now.KeepNowTime;

namespace WeCan.Api.Features.Now.KeepNowTime;

/// <summary>Closes finished sessions and tells publishers that theirs is about to end, every minute.</summary>
/// <remarks>
/// No rule waits for it: a session whose time is over is refused everywhere, however late this runs. Several servers may
/// run it, and each session is handled once.
/// </remarks>
internal sealed partial class NowTimeService(IServiceScopeFactory scopes, ILogger<NowTimeService> logger)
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

    /// <summary>Handles every session that is due. Returns false when it failed. Exposed for tests.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<KeepNowTimeHandler>().HandleAsync(cancellationToken);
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Keeping the time of sessions failed with {ExceptionType}. It runs again in a minute.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
