using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Profiles.SaveDiscoveryProfile;

/// <summary>Saves the caller's Discovery answers, finished or not.</summary>
/// <remarks>
/// <para>
/// A question may be left empty, so a person who stops half-way finds the answers again. An answer that is given must
/// follow its rule. A visible profile is the exception: it must stay complete, or be hidden first.
/// </para>
/// <para>Saving never makes a profile visible.</para>
/// </remarks>
public sealed class SaveDiscoveryProfileHandler(ICurrentCaller caller, IDiscoveryProfiles profiles,
    IApprovedPhotos photos, IPublicTextFilter filter, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<SaveDiscoveryProfileResult> HandleAsync(SaveDiscoveryProfileCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SaveDiscoveryProfileResult.Forbidden();
        }

        if (Intents(command.Intents) is not { } intents)
        {
            return new SaveDiscoveryProfileResult.InvalidIntents();
        }

        if (Codes(command.Interests, DiscoveryProfileRules.InterestsMax) is not { } interests)
        {
            return new SaveDiscoveryProfileResult.InvalidInterests();
        }

        if (command.AreaCode is not null && !DiscoveryProfileRules.IsChoiceCode(command.AreaCode))
        {
            return new SaveDiscoveryProfileResult.InvalidArea();
        }

        // An emptied text field is a question not answered yet, not a bio that is too short.
        var bio = string.IsNullOrWhiteSpace(command.Bio) ? null : Bio.TryCreate(command.Bio);
        if (bio is null && !string.IsNullOrWhiteSpace(command.Bio))
        {
            return new SaveDiscoveryProfileResult.InvalidBio();
        }

        if (bio?.HasContactDetails() == true)
        {
            return new SaveDiscoveryProfileResult.ContactDetails();
        }

        if (Codes(command.Languages, DiscoveryProfileRules.LanguagesMax) is not { } languages)
        {
            return new SaveDiscoveryProfileResult.InvalidLanguages();
        }

        if (bio is not null && !await filter.AllowsAsync(bio.Value, cancellationToken))
        {
            return new SaveDiscoveryProfileResult.TextNotAllowed();
        }

        var answers = new DiscoveryProfileAnswers(intents, interests, command.AreaCode, bio, languages,
            command.ShowAge);
        return await profiles.SaveAsync(account.UserId, answers, clock.GetUtcNow(), cancellationToken) switch
        {
            ProfileSave.Saved saved => new SaveDiscoveryProfileResult.Saved(DiscoveryProfileView.From(saved.Profile,
                await photos.AnyAsync(account.UserId, cancellationToken))),
            ProfileSave.UnknownChoice { Field: ChoiceField.Interests } =>
                new SaveDiscoveryProfileResult.InvalidInterests(),
            ProfileSave.UnknownChoice { Field: ChoiceField.Area } => new SaveDiscoveryProfileResult.InvalidArea(),
            ProfileSave.UnknownChoice { Field: ChoiceField.Languages } =>
                new SaveDiscoveryProfileResult.InvalidLanguages(),
            ProfileSave.Incomplete incomplete =>
                new SaveDiscoveryProfileResult.Incomplete(ProfileFieldCodes.Codes(incomplete.Missing)),
            ProfileSave.NotEligible => new SaveDiscoveryProfileResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected profile save outcome.")
        };
    }

    private static List<Intent>? Intents(IReadOnlyList<string?>? codes)
    {
        // More values than intents exist can only be repeats, so the list is refused before it is read.
        if (codes is null || codes.Count > Enum.GetValues<Intent>().Length)
        {
            return null;
        }

        var intents = new List<Intent>(codes.Count);
        foreach (var code in codes)
        {
            if (IntentCodes.Parse(code) is not { } intent || intents.Contains(intent))
            {
                return null;
            }

            intents.Add(intent);
        }

        return intents;
    }

    private static List<string>? Codes(IReadOnlyList<string?>? codes, int limit)
    {
        if (codes is null || codes.Count > limit)
        {
            return null;
        }

        var chosen = new List<string>(codes.Count);
        foreach (var code in codes)
        {
            if (code is null || !DiscoveryProfileRules.IsChoiceCode(code) || chosen.Contains(code))
            {
                return null;
            }

            chosen.Add(code);
        }

        return chosen;
    }
}
