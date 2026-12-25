namespace WeCan.Domain.Features.Moderation;

/// <summary>
/// What can wait for staff. Values match <c>staff_queue.kind</c> and are never renumbered. Each feature that needs a
/// check adds its own.
/// </summary>
public enum QueueItemKind : short
{
    /// <summary>The open reports about one record.</summary>
    ReportCase = 1,

    /// <summary>A photo that waits for its check.</summary>
    Photo = 2,

    /// <summary>A community, and later an event or a listing, that waits for its check (decisions C17, C18, C20).</summary>
    ContentCheck = 3,

    /// <summary>A read-only community that needs an owner (decision C26).</summary>
    OwnerlessCommunity = 4,

    /// <summary>A place that was reported, or whose source says something new (decision C19).</summary>
    Place = 5,

    /// <summary>An appeal against a suspension or ban (decision C42).</summary>
    Appeal = 6,

    /// <summary>A sign-up or a new account that matches a banned person (decision C41).</summary>
    SignUpReview = 7
}
