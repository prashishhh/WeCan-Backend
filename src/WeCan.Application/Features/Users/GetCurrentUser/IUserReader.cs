using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.GetCurrentUser;

/// <summary>Reads the account and profile fields the signed-in user may see about themselves.</summary>
public interface IUserReader
{
    /// <summary>Finds the account linked to an external provider's issuer and subject, or returns null.</summary>
    Task<User?> FindAsync(string issuer, string subject, CancellationToken cancellationToken);

    /// <summary>
    /// Finds an account registered with WeCan, which has no external issuer, by its identifier, or returns null.
    /// </summary>
    Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);
}
