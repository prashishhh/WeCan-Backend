namespace WeCan.Domain.Features.Moderation;

/// <summary>What staff tell a person inside the app. Values match <c>account_notices.kind</c> and are never renumbered.</summary>
public enum AccountNoticeKind : short
{
    /// <summary>The person broke a rule and was warned.</summary>
    Warning = 1,

    /// <summary>Something of the person was removed.</summary>
    ContentRemoved = 2,

    /// <summary>The person has to choose a new display name.</summary>
    NewDisplayNameRequired = 3,

    /// <summary>The person has to choose a new username.</summary>
    NewUsernameRequired = 4
}
