using WeCan.Application.Paging;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Now.Sessions;

/// <summary>The times people are free right now.</summary>
/// <remarks>
/// Nothing happens after the end time of a session, also while the job that closes it is late. A person whose profile is
/// hidden or whose account is not active has no open session: the database ends it with that change.
/// </remarks>
public interface INowSessions
{
    /// <summary>Starts a session. One whose time is over is closed in the same transaction.</summary>
    Task<NowStarting> StartAsync(Guid userId, NowPlan plan, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The caller's open session and last choices, or null when the account may not use Discovery.</summary>
    Task<OwnNow?> ReadOwnAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Pauses, shows again or ends a session of the caller. Repeating it changes nothing.</summary>
    Task<NowChange> ChangeAsync(Guid userId, Guid sessionId, NowAction action, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Makes a running session of the caller longer, together with the chats it opened. Repeating it changes nothing.
    /// </summary>
    /// <param name="userId">The caller.</param>
    /// <param name="sessionId">The session.</param>
    /// <param name="minutes">Its whole length from the start, one of <see cref="NowRules.Lengths"/>.</param>
    /// <param name="now">The present moment.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    Task<NowExtending> ExtendAsync(Guid userId, Guid sessionId, int minutes, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>One session that the caller finds in the list as well.</summary>
    Task<NowOpening> OpenAsync(Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The sessions the caller may see, the newest first.</summary>
    Task<NowReading> BrowseAsync(Guid userId, PageRequest page, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Closes the sessions whose time is over, and tells the publishers of those that are about to end. Returns the
    /// number of sessions handled.
    /// </summary>
    Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes sessions that closed some time ago, with their invitations. Returns their number.</summary>
    Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>What a publisher does with their session.</summary>
public enum NowAction
{
    /// <summary>Hide it for now.</summary>
    Pause,

    /// <summary>Show it again, after a pause or after a match that fell through.</summary>
    Resume,

    /// <summary>End it before its time.</summary>
    End
}

/// <summary>The outcome of pausing, showing again or ending, in the database.</summary>
public enum NowChange
{
    /// <summary>It is as wanted, now or already.</summary>
    Done,

    /// <summary>The session is over. Nothing changed.</summary>
    Ended,

    /// <summary>A matched session is hidden already and cannot be paused. Nothing changed.</summary>
    Matched,

    /// <summary>It does not exist for this caller.</summary>
    NotFound,

    /// <summary>The account may not use Discovery.</summary>
    NotEligible
}

/// <summary>The outcome of making a session longer, in the database.</summary>
public abstract record NowExtending
{
    private NowExtending() { }

    /// <summary>The session has the wanted length, now or already.</summary>
    public sealed record Extended(DateTimeOffset EndsAt) : NowExtending;

    /// <summary>It is longer already, and a session is never made shorter. Nothing changed.</summary>
    public sealed record NotLonger : NowExtending;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record Ended : NowExtending;

    /// <summary>It does not exist for this caller.</summary>
    public sealed record NotFound : NowExtending;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : NowExtending;
}

/// <summary>The outcome of starting a session, in the database.</summary>
public abstract record NowStarting
{
    private NowStarting() { }

    /// <summary>The session runs.</summary>
    public sealed record Started(Guid SessionId, DateTimeOffset EndsAt) : NowStarting;

    /// <summary>One runs already, maybe from another phone. Nothing changed.</summary>
    public sealed record AlreadyActive(Guid SessionId) : NowStarting;

    /// <summary>The category is not on the list. Nothing changed.</summary>
    public sealed record UnknownCategory : NowStarting;

    /// <summary>The area is not a city or municipality on the list. Nothing changed.</summary>
    public sealed record UnknownArea : NowStarting;

    /// <summary>The caller has not finished their setup. Nothing changed.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : NowStarting;

    /// <summary>The caller's profile is hidden. Nothing changed.</summary>
    public sealed record CallerHidden : NowStarting;

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    public sealed record NotEligible : NowStarting;
}

/// <summary>The outcome of browsing sessions, in the database.</summary>
public abstract record NowReading
{
    private NowReading() { }

    /// <summary>One page of the list.</summary>
    public sealed record Found(Page<NowCard> Page) : NowReading;

    /// <summary>The caller has not finished their own setup. A photo that waits for staff is no obstacle.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : NowReading;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : NowReading;
}

/// <summary>The outcome of opening one session, in the database.</summary>
public abstract record NowOpening
{
    private NowOpening() { }

    /// <summary>The session, as the list shows it.</summary>
    public sealed record Found(NowCard Card) : NowOpening;

    /// <summary>The caller has not finished their own setup. A photo that waits for staff is no obstacle.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : NowOpening;

    /// <summary>The caller does not find it now: it is over, hidden, their own or not meant for them.</summary>
    public sealed record NotFound : NowOpening;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : NowOpening;
}
