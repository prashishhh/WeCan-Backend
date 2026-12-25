using WeCan.Application.Features.Safety.PublicText;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.SuggestUsernames;

/// <summary>Suggests available handles using only the authenticated applicant's saved name.</summary>
public sealed class SuggestUsernamesHandler(ICurrentRegistration caller, IRegistrationProfiles profiles,
    PublicNameCheck names)
{
    /// <summary>Returns fewer suggestions when the bounded candidate set is exhausted.</summary>
    public async Task<ProfileResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new ProfileResult.VerificationRequired();
        }

        var draft = await profiles.ReadNameAsync(access, cancellationToken);
        if (draft?.FullName is not { } fullName)
        {
            return draft is null ? new ProfileResult.VerificationRequired() : new ProfileResult.StepRequired();
        }

        var candidates = new List<Username>();
        foreach (var candidate in UsernameSuggestions.Candidates(fullName))
        {
            if (await names.AllowsAsync(candidate, cancellationToken))
            {
                candidates.Add(candidate);
            }
        }

        return await profiles.AvailableAsync(access, candidates, cancellationToken) switch
        {
            null => new ProfileResult.VerificationRequired(),
            { DetailsSaved: false } => new ProfileResult.StepRequired(),
            var options => new ProfileResult.Suggestions(options.Available.Take(UsernameSuggestions.ResultLimit).ToArray())
        };
    }
}
