using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.SaveRegistrationConsents;

/// <summary>Records consent decisions on the authenticated draft.</summary>
public interface IRegistrationConsents
{
    /// <summary>
    /// Locks the draft and its credential, checks every decision against the published documents, then
    /// replaces the draft's decisions with exactly this set. An unchanged decision keeps its original time.
    /// </summary>
    Task<ConsentsOutcome> SaveAsync(RegistrationAccess access, IReadOnlyList<ConsentDecision> decisions,
        CancellationToken cancellationToken);
}

/// <summary>A parsed decision. The store confirms that the document is current and the action allowed.</summary>
public sealed record ConsentDecision(Guid DocumentId, string Version, ConsentAction Action);

/// <summary>A decision as stored on the draft, with the time the server recorded it.</summary>
public sealed record SavedConsent(Guid DocumentId, string DocumentType, string Version, ConsentAction Action,
    DateTimeOffset RecordedAt)
{
    /// <summary>The wire name of the action, such as <c>accept</c>.</summary>
    public string ActionName => RegistrationConsents.Name(Action);
}

/// <summary>The result of saving consent decisions.</summary>
public abstract record ConsentsOutcome
{
    private ConsentsOutcome() { }

    /// <summary>The credential is no longer valid.</summary>
    public sealed record VerificationRequired : ConsentsOutcome;

    /// <summary>Personal details or the username are not saved yet.</summary>
    public sealed record StepRequired : ConsentsOutcome;

    /// <summary>
    /// A document or version is unknown, a decision is not allowed for its document, a type appears twice, or a
    /// required decision is missing. Nothing was saved.
    /// </summary>
    public sealed record Invalid : ConsentsOutcome;

    /// <summary>A decision refers to a document that a newer material version replaced. Nothing was saved.</summary>
    public sealed record Outdated : ConsentsOutcome;

    /// <summary>
    /// No terms or privacy notice is published, so registration cannot be completed. An operator must publish both.
    /// </summary>
    public sealed record Unavailable : ConsentsOutcome;

    /// <summary>The draft now holds exactly these decisions.</summary>
    public sealed record Saved(IReadOnlyList<SavedConsent> Decisions) : ConsentsOutcome;
}
