namespace WeCan.Application.Features.Discovery.CleanUpDiscovery;

/// <summary>
/// Regular tidying of one feature's data. It never decides anything: every read and action already compares times
/// itself, so a late run changes nothing that a person can see.
/// The one exception is the end of a suspension, which a late run delays.
/// </summary>
public interface IDiscoveryCleanup
{
    /// <summary>A short name for the log.</summary>
    string Name { get; }

    /// <summary>Runs once and returns the number of rows changed. Several servers may run it at the same time.</summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}
