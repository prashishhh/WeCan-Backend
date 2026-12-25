using WeCan.Application.Features.Safety.PublicText;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.SavePersonalDetails;

/// <summary>Checks age on the server's UTC date and stores only validated details on the caller's draft.</summary>
public sealed class SavePersonalDetailsHandler(ICurrentRegistration caller, IRegistrationProfiles profiles,
    PublicNameCheck names, TimeProvider clock)
{
    /// <summary>An underage declaration ends this attempt. Malformed or future dates can be corrected.</summary>
    public async Task<ProfileResult> HandleAsync(string? fullName, string? displayName, DateOnly dateOfBirth,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new ProfileResult.VerificationRequired();
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (PersonalDetails.IsUnderage(dateOfBirth, today))
        {
            return await profiles.EndIneligibleAttemptAsync(access, cancellationToken);
        }

        if (PersonalDetails.TryCreate(fullName, displayName, dateOfBirth, today) is not { } details)
        {
            return new ProfileResult.Invalid();
        }

        // The full name is private and may come from a document, so only the public name is checked.
        return await names.AllowsAsync(details.DisplayName, cancellationToken)
            ? await profiles.SaveDetailsAsync(access, details, cancellationToken)
            : new ProfileResult.NameNotAllowed();
    }
}
