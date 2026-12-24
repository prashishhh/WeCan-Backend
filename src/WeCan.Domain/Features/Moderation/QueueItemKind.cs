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
    Photo = 2
}
