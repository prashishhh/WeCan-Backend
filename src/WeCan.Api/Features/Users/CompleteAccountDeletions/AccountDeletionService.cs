using WeCan.Application.Features.Users.CompleteAccountDeletions;

namespace WeCan.Api.Features.Users.CompleteAccountDeletions;

/// <summary>
/// Completes account deletions whose 30-day window has closed, every 15 minutes. Several servers may run it: each
/// account is completed under its own locks and rechecked inside the transaction, so it is completed once.
/// </summary>
internal sealed partial class AccountDeletionService(IServiceScopeFactory scopes,
    ILogger<AccountDeletionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(AccountDeletionSchedule.Interval);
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
            var completed = await scope.ServiceProvider.GetRequiredService<CompleteAccountDeletionsHandler>()
                .HandleAsync(cancellationToken);
            LogCompleted(logger, completed);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Account deletion completed {Count} deletions.")]
    private static partial void LogCompleted(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account deletion failed with {ExceptionType}. It runs again at the next interval.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
