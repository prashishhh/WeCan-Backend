using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>A person as Google or Apple confirmed them, after the provider's answer passed every protocol check.</summary>
/// <param name="Provider">The provider that authenticated the person.</param>
/// <param name="Subject">The provider's stable identifier for the person. Never shown or logged.</param>
/// <param name="VerifiedEmail">
/// The provider's address for the person when the provider marked it verified, otherwise null. It is never used to
/// find or link an account.
/// </param>
public sealed record ExternalIdentity(ExternalProvider Provider, string Subject, string? VerifiedEmail)
{
    /// <summary>Keeps the identifier and address out of any log line that formats the identity.</summary>
    public override string ToString() => $"{nameof(ExternalIdentity)} {Provider}";
}
