using WeCan.Application.Features.Safety.PublicText;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.CheckUsernameAvailability;

/// <summary>Checks a handle without revealing who owns it or why it is unavailable.</summary>
public sealed class CheckUsernameAvailabilityHandler(ICurrentRegistration caller, IRegistrationProfiles profiles,
    PublicNameCheck names)
{
    /// <summary>Requires completed personal details even when called outside the normal signup sequence.</summary>
    public async Task<ProfileResult> HandleAsync(string? username, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new ProfileResult.VerificationRequired();
        }

        if (Username.TryCreate(username) is not { } candidate)
        {
            return new ProfileResult.Invalid();
        }

        if (!await names.AllowsAsync(candidate, cancellationToken))
        {
            return new ProfileResult.NameNotAllowed();
        }

        return await profiles.AvailableAsync(access, [candidate], cancellationToken) switch
        {
            null => new ProfileResult.VerificationRequired(),
            { DetailsSaved: false } => new ProfileResult.StepRequired(),
            var options => new ProfileResult.Availability(candidate.Value, options.Available.Count > 0)
        };
    }
}
