using Microsoft.AspNetCore.SignalR;
using WeCan.Application.Features.Live;
using WeCan.Application.Features.Login.CheckSession;

namespace WeCan.Api.Features.Live;

/// <summary>Passes the signals of the database on to the phones connected to this server.</summary>
/// <remarks>
/// Every phone is told on its own, so a slow one holds up nobody. The device session is checked again each time before
/// the messages that wait for a phone are sent, so a device that was signed out hears nothing more. A phone that cannot
/// be told is disconnected. It connects again and reads everything, so nothing is lost.
/// </remarks>
internal sealed partial class LiveDeliveryService(ILiveSignals signals, LiveConnections connections,
    IHubContext<LiveHub> hub, IServiceScopeFactory scopes, ILogger<LiveDeliveryService> logger) : BackgroundService
{
    private static readonly TimeSpan ShortestPause = TimeSpan.FromSeconds(1);

    /// <summary>The longest pause while the database fails, so an outage is not made worse by constant retries.</summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The most sessions checked at the same time, so a signal to many phones leaves the database connections of the
    /// requests alone.
    /// </summary>
    private const int MostChecks = 8;

    /// <summary>How long the messages to one phone may take before it is disconnected.</summary>
    private static readonly TimeSpan DeliveryTime = TimeSpan.FromSeconds(5);

    private readonly SemaphoreSlim checks = new(MostChecks);

    public override void Dispose()
    {
        base.Dispose();
        checks.Dispose();
    }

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
                    Tell(connections.All(), LiveMessage.Refresh, stoppingToken);
                }, signal => Tell(connections.Of(signal.People), Message(signal), stoppingToken), stoppingToken);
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

    private static LiveMessage Message(LiveSignal signal) => signal is { Typing: { } person, SubjectId: { } chat }
        ? new LiveMessage(LiveHub.Typing, new LiveTyping(chat, person.UserId, person.DisplayName))
        : new LiveMessage(LiveHub.Changed, new LiveChange(signal.Kind, signal.SubjectId));

    private void Tell(IReadOnlyList<LiveConnection> phones, LiveMessage message, CancellationToken cancellationToken)
    {
        foreach (var phone in phones.Where(phone => phone.Add(message)))
        {
            // Not awaited, so a slow phone holds up neither the others nor the next signal. It never throws.
            _ = Task.Run(() => DeliverAsync(phone, cancellationToken), CancellationToken.None);
        }
    }

    /// <summary>Sends one phone everything that waits for it, until nothing does.</summary>
    private async Task DeliverAsync(LiveConnection phone, CancellationToken cancellationToken)
    {
        try
        {
            while (phone.Take() is { Count: > 0 } messages)
            {
                if (!await IsSignedInAsync(phone, cancellationToken))
                {
                    phone.Abort();
                    return;
                }

                await SendAsync(phone, messages, cancellationToken).WaitAsync(DeliveryTime, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The server stops, which closes every connection.
        }
#pragma warning disable CA1031 // One phone that cannot be told must not stop the others.
        catch (Exception failure)
#pragma warning restore CA1031
        {
            var exceptionType = failure.GetType().Name;
            LogNotDelivered(logger, exceptionType);
            phone.Abort();
        }
    }

    private async Task<bool> IsSignedInAsync(LiveConnection phone, CancellationToken cancellationToken)
    {
        await checks.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<CheckSessionHandler>()
                .HandleAsync(phone.SessionId, phone.UserId, cancellationToken);
        }
        finally
        {
            checks.Release();
        }
    }

    private async Task SendAsync(LiveConnection phone, IReadOnlyList<LiveMessage> messages,
        CancellationToken cancellationToken)
    {
        var client = hub.Clients.Client(phone.Id);
        foreach (var message in messages)
        {
            await client.SendCoreAsync(message.Name, message.Body is { } body ? [body] : [], cancellationToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Listening for live signals stopped with {ExceptionType}. It starts again, and every connected app reads its lists again.")]
    private static partial void LogLost(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Information, Message = "A live signal was not delivered because of {ExceptionType}. The connection is closed, and the app reads its lists when it connects again.")]
    private static partial void LogNotDelivered(ILogger logger, string exceptionType);
}
