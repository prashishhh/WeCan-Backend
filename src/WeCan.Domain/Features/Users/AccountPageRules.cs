namespace WeCan.Domain.Features.Users;

/// <summary>
/// Rules of the web page where people learn what happened to their account, appeal, and ask for its deletion without
/// the app (decision C42).
/// </summary>
public static class AccountPageRules
{
    /// <summary>How long a person has for the next step after they proved who they are. It leaves time to write.</summary>
    public static readonly TimeSpan VisitLifetime = TimeSpan.FromMinutes(15);

    /// <summary>Whether the holder of an account in this state may ask for its deletion.</summary>
    /// <remarks>A restriction is no reason to keep somebody's data against their will.</remarks>
    public static bool MayAskForDeletion(AccountStatus status) => status is AccountStatus.Active
        or AccountStatus.Suspended or AccountStatus.Banned or AccountStatus.Deactivated;
}
