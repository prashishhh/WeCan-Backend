namespace WeCan.Domain.Features.Users;

/// <summary>
/// Rules for deactivating an account (step 5B): the holder turns it off for a while, and nothing is removed. The
/// account is hidden and every device signed out until its holder signs in and chooses to reactivate it.
/// </summary>
public static class AccountDeactivationRules
{
    /// <summary>
    /// How recently the device asking to deactivate must have signed in, the same as for deleting the account, so an
    /// old or stolen token cannot hide an account from its holder.
    /// </summary>
    public static readonly TimeSpan RecentSignIn = AccountDeletionRules.RecentSignIn;

    /// <summary>How long the choice to reactivate, shown after a correct sign-in, can be used.</summary>
    public static readonly TimeSpan ReactivationChoiceLifetime = TimeSpan.FromMinutes(5);
}
