namespace WeCan.Application.Features.Users.GetCurrentUser;

/// <summary>Reads the signed-in user's own profile.</summary>
/// <remarks>
/// Tokens from WeCan's token server name the account directly; tokens from an external provider are mapped by issuer
/// and subject. Both paths apply the same rules: an unusable identity or an inactive account is refused, and an
/// identity without an account is not found.
/// </remarks>
public sealed class GetCurrentUserHandler(ICurrentCaller caller, IUserReader users)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    public async Task<GetCurrentUserResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not { } identity)
        {
            return new GetCurrentUserResult.Forbidden();
        }

        var user = identity switch
        {
            CallerIdentity.Account account => await users.FindByIdAsync(account.UserId, cancellationToken),
            CallerIdentity.External external =>
                await users.FindAsync(external.Issuer, external.Subject, cancellationToken),
            _ => throw new InvalidOperationException("Unexpected caller identity.")
        };
        return user switch
        {
            null => new GetCurrentUserResult.NotFound(),
            { CanReadProfile: false } => new GetCurrentUserResult.Forbidden(),
            _ => new GetCurrentUserResult.Found(user.Id, user.DisplayName)
        };
    }
}
