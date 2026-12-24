namespace WeCan.Application.Features.Staff.OpenStaffInvitation;

/// <summary>The outcome of opening an invitation. Contains no HTTP types.</summary>
public abstract record OpenStaffInvitationResult
{
    private OpenStaffInvitationResult() { }

    /// <summary>What the setup page shows.</summary>
    /// <param name="Name">The invited person.</param>
    /// <param name="Email">The address they will sign in with.</param>
    /// <param name="Role">The code of their role.</param>
    /// <param name="AuthenticatorAddress">The address to show as a QR code.</param>
    /// <param name="AuthenticatorSecret">The same secret to type by hand.</param>
    /// <param name="ExpiresAt">When the invitation stops working.</param>
    public sealed record Opened(string Name, string Email, string Role, string AuthenticatorAddress,
        string AuthenticatorSecret, DateTimeOffset ExpiresAt) : OpenStaffInvitationResult;

    /// <summary>The invitation is unknown, used or expired.</summary>
    public sealed record Invalid : OpenStaffInvitationResult;

    /// <summary>Too many attempts from this network.</summary>
    public sealed record Limited(TimeSpan RetryAfter) : OpenStaffInvitationResult;
}
