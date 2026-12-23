namespace WeCan.Application.Features.Users.GetCurrentUser;

/// <summary>Reads the verified identity of the caller from the current request's validated access token.</summary>
public interface ICurrentCaller
{
    /// <summary>
    /// Returns the caller's identity, or null when the request carries no usable identity. Values supplied in
    /// headers, query parameters or the body are never used.
    /// </summary>
    CallerIdentity? GetIdentity();
}

/// <summary>Who an access token speaks for, by the issuer that signed it (decision 0003).</summary>
public abstract record CallerIdentity
{
    private CallerIdentity() { }

    /// <summary>A token from an external identity provider, mapped to an account by issuer and subject.</summary>
    /// <param name="Issuer">The provider's issuer.</param>
    /// <param name="Subject">The provider's stable identifier for the person.</param>
    public sealed record External(string Issuer, string Subject) : CallerIdentity;

    /// <summary>A token from WeCan's own token server, whose subject is the account identifier itself.</summary>
    /// <param name="UserId">The account the token was issued to.</param>
    /// <param name="SessionId">The device session the token belongs to, already checked to be live.</param>
    public sealed record Account(Guid UserId, Guid SessionId) : CallerIdentity;
}
