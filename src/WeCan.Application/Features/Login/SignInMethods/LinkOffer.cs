namespace WeCan.Application.Features.Login.SignInMethods;

/// <summary>A link offer the browser brought to a password sign-in.</summary>
/// <param name="Token">The offer from the browser's cookie.</param>
/// <param name="RequestBinding">The digest of the current authorization request.</param>
public sealed record LinkOffer(string? Token, byte[] RequestBinding)
{
    /// <summary>Keeps the offer out of any log line that formats it.</summary>
    public override string ToString() => nameof(LinkOffer);
}
