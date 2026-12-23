namespace WeCan.Application.Features.Login.Sessions;

/// <summary>Finds where to send account notices.</summary>
public interface IAccountEmails
{
    /// <summary>Returns the account's confirmed email address, or null when it has none.</summary>
    Task<string?> FindConfirmedAsync(Guid userId, CancellationToken cancellationToken);
}
