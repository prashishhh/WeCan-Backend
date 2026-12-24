using Microsoft.AspNetCore.SignalR;
using WeCan.Application.Features.Live;
using WeCan.Application.Features.Login.CheckSession;

namespace WeCan.Api.Features.Live;

/// <summary>Passes the signals of the database on to the phones connected to this server.</summary>
/// <remarks>
/// The device session is checked again before every signal, so a device that was signed out hears nothing more. A phone
/// that cannot be told is disconnected. It connects again and reads everything, so nothing is lost.
/// </remarks>
internal sealed partial class LiveDeliveryService(ILiveSignals signals, LiveConnections connections,
    IHubContext<LiveHub> hub, IServiceScopeFactory scopes, ILogger<LiveDeliveryService> logger) : BackgroundService
{
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(1);

    /// <summary>The longest pause while the database fails, so an outage is not made worse by constant retries.</summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);

    /// <summary>How long one slow phone may hold up the others.</summary>
    private static readonly TimeSpan DeliveryTime = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var pause = ShortestPause;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await signals.ListenAsync(() =>
                {
                    pause = ShortestPause;
                    // Signals sent while nobody listened are gone, so every phone is asked to read again.
                    return TellAsync(connections.All(), LiveHub.Refresh, change: null, stoppingToken);
                }, signal => TellAsync(connections.Of(signal.People), LiveHub.Changed,
                    new LiveChange(signal.Kind, signal.SubjectId), stoppingToken), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // Any failure must be contained: an unhandled exception here would stop the host.
            catch (Exception failure)
#pragma warning restore CA1031
            {
                LogLost(logger, failure.GetType().Name);
            }

            await Task.Delay(pause, stoppingToken);
            pause = TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, LongestPause.Ticks));
        }
    }

    private Task TellAsync(IReadOnlyList<LiveConnection> phones, string message, LiveChange? change,
        CancellationToken cancellationToken) =>
        Task.WhenAll(phones.Select(phone => TellAsync(phone, message, change, cancellationToken)));

    private async Task TellAsync(LiveConnection phone, string message, LiveChange? change,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<CheckSessionHandler>()
                .HandleAsync(phone.SessionId, phone.UserId, cancellationToken))
            {
                await hub.Clients.Client(phone.Id)
                    .SendCoreAsync(message, change is null ? [] : [change], cancellationToken)
                    .WaitAsync(DeliveryTime, cancellationToken);
                return;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // One phone that cannot be told must not stop the others.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            var exceptionType = failure.GetType().Name;
            LogNotDelivered(logger, exceptionType);
        }

        phone.Abort();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listening for live signals stopped with {ExceptionType}. It starts again, and every connected app reads its lists again.")]
    private static partial void LogLost(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "A live signal was not delivered because of {ExceptionType}. The connection is closed, and the app reads its lists when it connects again.")]
    private static partial void LogNotDelivered(ILogger logger, string exceptionType);
}

/// <summary>What the app is told.</summary>
/// <param name="Kind">What changed: conversation or notifications. The app ignores a kind it does not know.</param>
/// <param name="Id">The record to read again, or null when the kind says it all.</param>
internal sealed record LiveChange(string Kind, Guid? Id);
