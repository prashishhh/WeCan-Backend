using WeCan.Application.Features.Registration.Cleanup;

namespace WeCan.Api.Features.Registration.Cleanup;

/// <summary>
/// Runs registration cleanup when the host starts and then every <see cref="RegistrationCleanupSchedule.Interval"/>.
/// </summary>
/// <remarks>
/// A failed pass is logged and retried at the next interval; it never stops the host. Logs contain only counts and
/// the exception type, never row contents.
/// </remarks>
internal sealed partial class RegistrationCleanupService(IServiceScopeFactory scopes,
    ILogger<RegistrationCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RegistrationCleanupSchedule.Interval);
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
            var report = await scope.ServiceProvider.GetRequiredService<IRegistrationCleanup>()
                .PurgeAsync(cancellationToken);
            if (report is null)
            {
                LogSkipped(logger);
            }
            else
            {
                LogCompleted(logger, report.Drafts, report.Tokens, report.Challenges, report.Sends,
                    report.IdempotencyRecords, report.SecurityEvents, report.RateLimitWindows, report.SignInTickets,
                    report.Handoffs, report.LinkOffers, report.DeletionCancelChoices, report.UnlinkedAppleTokens,
                    report.ReactivationChoices, report.AccountPageVisits);
            }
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

    [LoggerMessage(Level = LogLevel.Debug, Message = "Registration cleanup skipped: another server is running it.")]
    private static partial void LogSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Registration cleanup removed {Drafts} drafts, {Tokens} tokens, {Challenges} codes, {Sends} send records, {IdempotencyRecords} idempotency records, {SecurityEvents} security events, {RateLimitWindows} rate-limit windows, {SignInTickets} provider sign-in tickets, {Handoffs} sign-up handoff codes, {LinkOffers} link offers, {DeletionCancelChoices} deletion cancel choices, {UnlinkedAppleTokens} unlinked Apple tokens, {ReactivationChoices} reactivation choices and {AccountPageVisits} visits of the account page.")]
    private static partial void LogCompleted(ILogger logger, int drafts, int tokens, int challenges, int sends,
        int idempotencyRecords, int securityEvents, int rateLimitWindows, int signInTickets, int handoffs,
        int linkOffers, int deletionCancelChoices, int unlinkedAppleTokens, int reactivationChoices,
        int accountPageVisits);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Registration cleanup failed with {ExceptionType}. It runs again at the next interval.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
