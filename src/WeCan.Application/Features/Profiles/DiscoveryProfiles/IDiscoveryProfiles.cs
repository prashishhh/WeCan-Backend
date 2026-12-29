using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Profiles.DiscoveryProfiles;

/// <summary>
/// Reads and changes the Discovery profile of one account. Each change runs in one transaction that rechecks, under a
/// lock on the account, that it may use Discovery: active, with a recorded birth date, and 18 or over.
/// </summary>
public interface IDiscoveryProfiles
{
    /// <summary>
    /// The profile, with every answer empty before the first save, or null when the account may not use Discovery.
    /// </summary>
    Task<DiscoveryProfileState?> ReadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces every answer. Unfinished answers are kept while the profile is hidden; a visible profile is never left
    /// without a required answer.
    /// </summary>
    Task<ProfileSave> SaveAsync(Guid userId, DiscoveryProfileAnswers answers, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Shows a complete profile to others and records the acceptance of the discovery document the person was shown.
    /// Repeating it for the same document changes and records nothing.
    /// </summary>
    Task<VisibilityChange> ShowAsync(Guid userId, Guid consentDocumentId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Hides the profile and records the withdrawal of the consent it was shown under. A hidden profile stays as it is.
    /// </summary>
    Task<VisibilityChange> HideAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Checked answers of a Discovery profile. An empty list or null is a question not answered yet.</summary>
/// <param name="Intents">What the person looks for, without repeats.</param>
/// <param name="Interests">Codes of the chosen interests, without repeats.</param>
/// <param name="AreaCode">Code of the city or municipality.</param>
/// <param name="Bio">The public text.</param>
/// <param name="Languages">Codes of the chosen languages, without repeats.</param>
/// <param name="ShowAge">Whether others may see the person's age in years.</param>
public sealed record DiscoveryProfileAnswers(IReadOnlyList<Intent> Intents, IReadOnlyList<string> Interests,
    string? AreaCode, Bio? Bio, IReadOnlyList<string> Languages, bool ShowAge);

/// <summary>A stored Discovery profile.</summary>
/// <param name="Intents">What the person looks for.</param>
/// <param name="Interests">Codes of the chosen interests.</param>
/// <param name="Area">The city or municipality.</param>
/// <param name="Bio">The public text.</param>
/// <param name="Languages">Codes of the chosen languages.</param>
/// <param name="ShowAge">Whether others may see the person's age in years.</param>
/// <param name="Age">The person's own age in years, also while others may not see it.</param>
/// <param name="IsVisible">Whether the person turned visibility on.</param>
/// <param name="HasMainPhoto">Whether staff approved a photo that shows the person's face (decisions C6 and C38).</param>
/// <param name="ConsentDocument">The document to accept before appearing, or null while none is published.</param>
public sealed record DiscoveryProfileState(IReadOnlyList<Intent> Intents, IReadOnlyList<string> Interests,
    AreaChoice? Area, string? Bio, IReadOnlyList<string> Languages, bool ShowAge, int Age,
    bool IsVisible, bool HasMainPhoto, DiscoveryConsentDocument? ConsentDocument);

/// <summary>The published document that explains what appearing in Discovery shows to others.</summary>
public sealed record DiscoveryConsentDocument(Guid Id, string Version, Uri Url);

/// <summary>The outcome of saving the answers in the database.</summary>
public abstract record ProfileSave
{
    private ProfileSave() { }

    /// <summary>The answers were saved.</summary>
    public sealed record Saved(DiscoveryProfileState Profile) : ProfileSave;

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    public sealed record NotEligible : ProfileSave;

    /// <summary>A code of the given field is not on its list. Nothing changed.</summary>
    public sealed record UnknownChoice(ChoiceField Field) : ProfileSave;

    /// <summary>The profile is visible and the answers would leave required fields empty. Nothing changed.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : ProfileSave;
}

/// <summary>An answer chosen from a list in the database.</summary>
public enum ChoiceField
{
    /// <summary>The interests.</summary>
    Interests,

    /// <summary>The city or municipality.</summary>
    Area,

    /// <summary>The languages.</summary>
    Languages
}

/// <summary>The outcome of turning visibility on or off in the database.</summary>
public abstract record VisibilityChange
{
    private VisibilityChange() { }

    /// <summary>The profile now has the wanted visibility, or already had it.</summary>
    public sealed record Done : VisibilityChange;

    /// <summary>The account may not use Discovery. Nothing changed.</summary>
    public sealed record NotEligible : VisibilityChange;

    /// <summary>Required fields are empty. Nothing changed.</summary>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : VisibilityChange;

    /// <summary>The accepted document is not the current one. Nothing changed.</summary>
    public sealed record ConsentOutdated : VisibilityChange;

    /// <summary>No discovery document is published, so nobody can appear. Nothing changed.</summary>
    public sealed record ConsentUnavailable : VisibilityChange;
}
