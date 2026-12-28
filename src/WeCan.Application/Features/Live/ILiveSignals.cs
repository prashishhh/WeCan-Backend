namespace WeCan.Application.Features.Live;

/// <summary>
/// Signals that something changed for some people, sent to every API server when the change commits. The database sends
/// them, so a change on one server reaches a phone that is connected to another.
/// </summary>
public interface ILiveSignals
{
    /// <summary>
    /// Listens until cancelled, and fails when the connection to the database is lost. Signals sent while nobody
    /// listened are gone, so after each start the phones are asked to read what they missed.
    /// </summary>
    /// <param name="onListening">Called once, when signals are received from now on.</param>
    /// <param name="onSignal">Called for each signal, in order. It must return at once, because the next signal waits for it.
    /// </param>
    /// <param name="cancellationToken">Stops listening.</param>
    Task ListenAsync(Action onListening, Action<LiveSignal> onSignal, CancellationToken cancellationToken);
}

/// <summary>One change. It holds identifiers only, and the app reads the change through the normal routes.</summary>
/// <param name="Kind">What changed: <c>conversation</c>, <c>notifications</c> or <c>now</c>.</param>
/// <param name="SubjectId">The record that changed, or null when the kind says it all.</param>
/// <param name="People">The accounts it concerns.</param>
public sealed record LiveSignal(string Kind, Guid? SubjectId, IReadOnlyCollection<Guid> People);
