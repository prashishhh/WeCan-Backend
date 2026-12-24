namespace WeCan.Api.Features.Staff.OpenStaffInvitation;

/// <summary>What the setup page shows to the invited person.</summary>
/// <param name="Name">The person's name.</param>
/// <param name="Email">The address they will sign in with.</param>
/// <param name="Role">staff or manager.</param>
/// <param name="AuthenticatorAddress">The otpauth address to show as a QR code. Never store or log it.</param>
/// <param name="AuthenticatorSecret">The same secret, to type into the authenticator app by hand.</param>
/// <param name="ExpiresAt">When the invitation stops working.</param>
public sealed record OpenStaffInvitationResponse(string Name, string Email, string Role, string AuthenticatorAddress,
    string AuthenticatorSecret, DateTimeOffset ExpiresAt);
