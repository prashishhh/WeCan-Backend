using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.Invitations;

/// <summary>Makes invitation secrets and sends them once the invitation is stored.</summary>
public sealed class StaffInvitationIssuer(IVerificationHasher hasher, StaffDashboard dashboard,
    IStaffInvitationEmailSender emails)
{
    /// <summary>A new secret with the keyed verifier that is stored in its place.</summary>
    public (string Token, byte[] Verifier) Create()
    {
        var token = StaffRules.GenerateToken();
        return (token, hasher.StaffInvitationVerifier(token));
    }

    /// <summary>The link that uses the secret.</summary>
    public Uri Link(string token) => dashboard.InvitationLink(token);

    /// <summary>
    /// Sends the link. The invitation is already stored, so the send does not stop when the caller disconnects, and a
    /// failure is reported so that the manager can send another.
    /// </summary>
    public Task<bool> SendAsync(string email, string token) =>
        emails.SendStaffInvitationAsync(email, Link(token), StaffRules.InvitationLifetime, CancellationToken.None);
}
