namespace WeCan.Application.Features.Users.GetCurrentUser;

public abstract record GetCurrentUserResult
{
    private GetCurrentUserResult() { }

    public sealed record Found(Guid Id, string DisplayName) : GetCurrentUserResult;
    public sealed record Forbidden : GetCurrentUserResult;
    public sealed record NotFound : GetCurrentUserResult;
}
