namespace WeCan.Application.Features.Login.ExternalSignIn;

/// <summary>Decides what a confirmed provider identity leads to, in one transaction per identity.</summary>
public interface IExternalAccounts
{
    /// <summary>
    /// Returns the account linked to the identity. Without one, refuses an identity whose verified address an
    /// account already has, and otherwise starts a verified sign-up draft for it, or resumes its live one, and stores
    /// the handoff code that gives the app the draft.
    /// </summary>
    Task<ExternalResolution> ResolveAsync(ExternalIdentity identity, ProviderSignUp signUp,
        CancellationToken cancellationToken);

    /// <summary>Returns the account linked to the identity, or null. Starts and changes nothing.</summary>
    Task<Guid?> FindLinkedAsync(ExternalIdentity identity, CancellationToken cancellationToken);
}

/// <summary>The sign-up to start when the identity has no account.</summary>
/// <param name="DraftId">The identifier for a new draft. An existing live draft keeps its own.</param>
/// <param name="HandoffId">The handoff row identifier.</param>
/// <param name="HandoffVerifier">The keyed verifier stored in place of the handoff code.</param>
/// <param name="CodeChallenge">The authorization request's PKCE S256 challenge, which redeeming must match.</param>
/// <param name="Now">When the sign-in happened.</param>
public sealed record ProviderSignUp(Guid DraftId, Guid HandoffId, byte[] HandoffVerifier, string CodeChallenge,
    DateTimeOffset Now);

/// <summary>What a provider identity leads to.</summary>
public abstract record ExternalResolution
{
    private ExternalResolution() { }

    /// <summary>The identity is linked to this account. Whether it may sign in is decided by device admission.</summary>
    public sealed record Linked(Guid UserId) : ExternalResolution;

    /// <summary>No account is linked, but one already has the identity's verified address. Nothing was stored.</summary>
    public sealed record AddressInUse : ExternalResolution;

    /// <summary>A sign-up draft was started, or a live one resumed, and the handoff code stored.</summary>
    public sealed record SignUpStarted(bool Resumed) : ExternalResolution;
}
