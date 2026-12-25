namespace WeCan.Application.Features.Users.AccountPage;

/// <summary>Stores the short visits of the account page, and the appeals sent from it.</summary>
public interface IAccountPageVisits
{
    /// <summary>What the holder of an account may know about it, or null when it is deleted.</summary>
    Task<AccountStanding?> FindStandingAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a single-use proof with the security stamp read with the password. Only the token's hash is kept.
    /// </summary>
    Task CreateAsync(Guid userId, string token, string? credentialStamp, DateTimeOffset now, DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    /// <summary>
    /// Uses a proof up. Returns null when it is unknown, used or expired, or the password changed since. Of two
    /// concurrent uses, only one succeeds.
    /// </summary>
    Task<ProvenAccount?> UseAsync(string token, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Saves an appeal against the restriction in force. Returns false when there is none, or it was appealed already.
    /// </summary>
    Task<bool> AppealAsync(Guid userId, string text, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>An account whose holder proved who they are a moment ago.</summary>
/// <param name="UserId">The account.</param>
/// <param name="CredentialStamp">Its security stamp when a password was accepted, or null for another proof.</param>
public sealed record ProvenAccount(Guid UserId, string? CredentialStamp)
{
    /// <summary>Keeps the stamp out of any log line that formats the account.</summary>
    public override string ToString() => nameof(ProvenAccount);
}
