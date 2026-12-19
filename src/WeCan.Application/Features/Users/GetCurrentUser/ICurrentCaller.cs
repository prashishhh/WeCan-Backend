namespace WeCan.Application.Features.Users.GetCurrentUser;

public interface ICurrentCaller
{
    (string Issuer, string Subject)? GetIdentity();
}
