namespace WeCan.Domain.Features.Users;

/// <summary>
/// Rules for deleting an account at its holder's request (registration requirements, section 7).
/// </summary>
/// <remarks>
/// <para>
/// A request hides the account at once and signs out every device. The holder has <see cref="RecoveryWindow"/> to
/// cancel, which takes a sign-in and an explicit choice: signing in alone never cancels a deletion. When the window
/// closes, the account's personal data is removed, its email address and phone number become free for a new sign-up,
/// and its username stays unavailable for <see cref="UsernameHold"/> more.
/// </para>
/// <para>
/// The request is a sensitive change, so the calling session must have signed in or been confirmed within
/// <see cref="RecentSignIn"/>.
/// </para>
/// </remarks>
public static class AccountDeletionRules
{
    /// <summary>How long a deletion can be cancelled after it was requested.</summary>
    public static readonly TimeSpan RecoveryWindow = TimeSpan.FromDays(30);

    /// <summary>How long a deleted account's username stays unavailable after the deletion completes.</summary>
    public static readonly TimeSpan UsernameHold = TimeSpan.FromDays(90);

    /// <summary>How recently the calling session must have signed in to request a deletion.</summary>
    public static readonly TimeSpan RecentSignIn = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long the choice to cancel a deletion, shown on the sign-in page after a correct sign-in, stays usable.
    /// </summary>
    public static readonly TimeSpan CancelChoiceLifetime = TimeSpan.FromMinutes(5);

    /// <summary>When a deletion requested at <paramref name="requestedAt"/> completes.</summary>
    public static DateTimeOffset DueAt(DateTimeOffset requestedAt) => requestedAt + RecoveryWindow;

    /// <summary>Until when a username of an account deleted at <paramref name="deletedAt"/> stays unavailable.</summary>
    public static DateTimeOffset UsernameReleaseAt(DateTimeOffset deletedAt) => deletedAt + UsernameHold;
}
