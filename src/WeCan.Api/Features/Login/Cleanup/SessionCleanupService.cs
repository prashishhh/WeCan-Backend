using WeCan.Application.Features.Login.Cleanup;

namespace WeCan.Api.Features.Login.Cleanup;

/// <summary>
/// Runs session cleanup when the host starts and then every <see cref="SessionCleanupSchedule.Interval"/>, while the
/// token server is on.
/// </summary>
/// <remarks>
/// Every server may run it: each statement only removes rows whose retention has ended, so overlapping passes remove
/// nothing twice. A failed pass is logged and retried at the next interval; it never stops the host. Logs contain
/// only counts and the exception type.
/// </remarks>
internal sealed partial class SessionCleanupService(IServiceScopeFactory scopes,
    ILogger<SessionCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SessionCleanupSchedule.Interval);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Runs one pass and reports the outcome in the log. Exposed for tests.</summary>
    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var report = await scope.ServiceProvider.GetRequiredService<ISessionCleanup>().PurgeAsync(cancellationToken);
            LogCompleted(logger, report.Sessions, report.Selections, report.Confirmations,
                report.ResetTokens, report.Tokens, report.Authorizations);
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
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Session cleanup removed {Sessions} ended sessions, {Selections} device choices, {Confirmations} confirmations, {ResetTokens} reset tokens, {Tokens} token entries and {Authorizations} authorizations.")]
    private static partial void LogCompleted(ILogger logger, long sessions, long selections,
        long confirmations, long resetTokens, long tokens, long authorizations);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session cleanup failed with {ExceptionType}. It runs again at the next interval.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
