namespace WeCan.Application.Features.Users.GetCurrentUser;

public sealed class GetCurrentUserHandler(ICurrentCaller caller, IUserReader users)
{
    public async Task<GetCurrentUserResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not { } identity)
        {
            return new GetCurrentUserResult.Forbidden();
        }

        var user = await users.FindAsync(identity.Issuer, identity.Subject, cancellationToken);
        return user switch
        {
            null => new GetCurrentUserResult.NotFound(),
            { CanReadProfile: false } => new GetCurrentUserResult.Forbidden(),
            _ => new GetCurrentUserResult.Found(user.Id, user.DisplayName)
        };
    }
}
