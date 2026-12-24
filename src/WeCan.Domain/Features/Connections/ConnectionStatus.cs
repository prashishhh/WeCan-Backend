namespace WeCan.Domain.Features.Connections;

/// <summary>
/// The state of a request and of the connection it can become. Values match <c>connections.status</c> and are never
/// renumbered.
/// </summary>
public enum ConnectionStatus
{
    /// <summary>Waiting for an answer.</summary>
    Pending = 1,

    /// <summary>Accepted: the two people are connected.</summary>
    Accepted = 2,

    /// <summary>Declined by the person who was asked.</summary>
    Declined = 3,

    /// <summary>Taken back by the sender, or ended by a block, before an answer.</summary>
    Cancelled = 4,

    /// <summary>Not answered in time.</summary>
    Expired = 5,

    /// <summary>A connection that one of the two people, or a block, ended.</summary>
    Removed = 6
}
