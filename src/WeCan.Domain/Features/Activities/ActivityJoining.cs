namespace WeCan.Domain.Features.Activities;

/// <summary>How people get a seat. Values match <c>activities.joining</c> and are never renumbered.</summary>
public enum ActivityJoining
{
    /// <summary>At once, while seats remain.</summary>
    Open = 1,

    /// <summary>When the host accepts their request.</summary>
    Approval = 2
}
