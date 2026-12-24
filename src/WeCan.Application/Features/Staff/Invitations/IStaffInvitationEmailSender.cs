namespace WeCan.Application.Features.Staff.Invitations;

/// <summary>Sends invitations to the team.</summary>
public interface IStaffInvitationEmailSender
{
    /// <summary>Sends one invitation. Returns whether the email provider accepted it; a failure is never retried.</summary>
    /// <param name="email">The invited address.</param>
    /// <param name="link">The link that sets up the account. It holds a secret and is never logged.</param>
    /// <param name="expiresIn">How long the link works.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendStaffInvitationAsync(string email, Uri link, TimeSpan expiresIn, CancellationToken cancellationToken);
}
