using System.Security.Claims;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Api.Features.Users.GetCurrentUser;

/// <summary>Reads the caller's identity from the authenticated principal only, never from request values.</summary>
internal sealed class HttpCurrentCaller(IHttpContextAccessor accessor, AccountTokens accountTokens) : ICurrentCaller
{
    /// <inheritdoc />
    public CallerIdentity? GetIdentity()
    {
        if (accessor.HttpContext?.User.Identity is not ClaimsIdentity { IsAuthenticated: true } identity)
        {
            return null;
        }

        var issuer = SingleValue(identity, "iss");
        var subject = SingleValue(identity, "sub");
        if (issuer is null || subject is null)
        {
            return null;
        }

        // WeCan tokens are validated only by the token server's own scheme, which also checked that the session is
        // live. Their subject is the account id.
        if (accountTokens.IsWeCanIssuer(issuer))
        {
            return Guid.TryParseExact(subject, "D", out var userId)
                && Guid.TryParseExact(SingleValue(identity, "sid"), "D", out var sessionId)
                    ? new CallerIdentity.Account(userId, sessionId)
                    : null;
        }

        return new CallerIdentity.External(issuer, subject);
    }

    private static string? SingleValue(ClaimsIdentity identity, string type)
    {
        var values = identity.FindAll(type).Take(2).ToArray();
        return values.Length == 1 && values[0].ValueType == ClaimValueTypes.String
            && !string.IsNullOrWhiteSpace(values[0].Value) ? values[0].Value : null;
    }
}
