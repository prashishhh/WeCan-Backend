using WeCan.Application.Features.Login.PasswordReset;

namespace WeCan.Api.Features.Login.PasswordReset;

/// <summary>
/// Delivers queued password reset codes in the background, a few at a time, while the token server is on.
/// </summary>
/// <remarks>
/// Each code is sent once, in its own scope. A failed send is logged with only the channel and never retried, and an
/// unexpected failure is logged with only its exception type; neither stops the service. Addresses, numbers and codes
/// never reach the log.
/// </remarks>
internal sealed partial class PasswordResetDeliveryService(PasswordResetOutbox queue, IServiceScopeFactory scopes,
    ILogger<PasswordResetDeliveryService> logger) : BackgroundService
{
    // Sends in flight at once. Each waits at most for the provider's own timeout.
    private const int Concurrency = 4;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Parallel.ForEachAsync(queue.ReadAllAsync(stoppingToken),
            new ParallelOptions { MaxDegreeOfParallelism = Concurrency, CancellationToken = stoppingToken },
            async (message, cancellationToken) => await DeliverAsync(message, cancellationToken));

    /// <summary>Sends one code and logs a failure. Exposed for tests.</summary>
    internal async Task DeliverAsync(PasswordResetCode message, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sent = await scope.ServiceProvider.GetRequiredService<SendPasswordResetCodeHandler>()
                .HandleAsync(message, cancellationToken);
            if (!sent)
            {
                LogUndelivered(logger, message.Channel.ToString());
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The host is stopping. The code is not sent; the person can ask for another.
        }
#pragma warning disable CA1031 // One failed send must not stop delivery of the others; only the type is logged.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            LogFailed(logger, failure.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A password reset code was not delivered by {Channel}.")]
    private static partial void LogUndelivered(ILogger logger, string channel);

    [LoggerMessage(Level = LogLevel.Error, Message = "Delivering a password reset code failed with {ExceptionType}.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
