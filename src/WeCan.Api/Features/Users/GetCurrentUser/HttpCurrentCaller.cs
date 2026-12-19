using System.Security.Claims;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Api.Features.Users.GetCurrentUser;

internal sealed class HttpCurrentCaller(IHttpContextAccessor accessor) : ICurrentCaller
{
    public (string Issuer, string Subject)? GetIdentity()
    {
        if (accessor.HttpContext?.User.Identity is not ClaimsIdentity { IsAuthenticated: true } identity)
        {
            return null;
        }

        var issuer = SingleValue(identity, "iss");
        var subject = SingleValue(identity, "sub");
        return issuer is null || subject is null ? null : (issuer, subject);
    }

    private static string? SingleValue(ClaimsIdentity identity, string type)
    {
        var values = identity.FindAll(type).Take(2).ToArray();
        return values.Length == 1 && values[0].ValueType == ClaimValueTypes.String
            && !string.IsNullOrWhiteSpace(values[0].Value) ? values[0].Value : null;
    }
}
