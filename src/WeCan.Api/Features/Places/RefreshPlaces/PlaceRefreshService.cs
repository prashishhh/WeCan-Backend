using WeCan.Application.Features.Places.RefreshPlaces;

namespace WeCan.Api.Features.Places.RefreshPlaces;

/// <summary>Asks every hour whether the places should be read from their source again, which happens once a week.</summary>
/// <remarks>
/// The app reads only the stored places, so nothing waits for this, and an outage of the source changes nothing. Several
/// servers may run it: the database gives the turn to one.
/// </remarks>
internal sealed partial class PlaceRefreshService(IServiceScopeFactory scopes, ILogger<PlaceRefreshService> logger)
    : BackgroundService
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

    /// <summary>Refreshes the places when that is due. Returns false when it failed. Exposed for tests.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            switch (await scope.ServiceProvider.GetRequiredService<RefreshPlacesHandler>()
                .HandleAsync(cancellationToken))
            {
                case { IsRefused: true }:
                    LogRefused(logger);
                    return false;
                case { } done:
                    LogRefreshed(logger, done.Added, done.Changed, done.Missing);
                    break;
            }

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

    [LoggerMessage(Level = LogLevel.Information, Message = "Places refreshed: {Added} added, {Changed} changed, {Missing} missing.")]
    private static partial void LogRefreshed(ILogger logger, int added, int changed, int missing);

    [LoggerMessage(Level = LogLevel.Error, Message = "The source of the places lacks far too many of them. Nothing was changed, and it is read again later.")]
    private static partial void LogRefused(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Refreshing the places failed with {ExceptionType}. They stay as they are, and it is tried again later.")]
    private static partial void LogFailed(ILogger logger, string exceptionType);
}
