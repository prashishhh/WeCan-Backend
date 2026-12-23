using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.SavePersonalDetails;

/// <summary>Checks age on the server's UTC date and stores only validated details on the caller's draft.</summary>
public sealed class SavePersonalDetailsHandler(ICurrentRegistration caller, IRegistrationProfiles profiles,
    TimeProvider clock)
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

        return PersonalDetails.TryCreate(fullName, displayName, dateOfBirth, today) is { } details
            ? await profiles.SaveDetailsAsync(access, details, cancellationToken)
            : new ProfileResult.Invalid();
    }
}
