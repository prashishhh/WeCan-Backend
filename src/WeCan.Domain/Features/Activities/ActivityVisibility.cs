namespace WeCan.Domain.Features.Activities;

/// <summary>Who can find an activity. Values match <c>activities.visibility</c> and are never renumbered.</summary>
public enum ActivityVisibility
{
    /// <summary>Everyone in Discovery.</summary>
    Public = 1,

    /// <summary>The people its host invited.</summary>
    InviteOnly = 2,

    /// <summary>The members of the community it belongs to.</summary>
    Community = 3
}
