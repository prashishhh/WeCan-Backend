using WeCan.Application.Features.Safety.PublicText;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.SaveUsername;

/// <summary>Records an editable username candidate. Drafts never block other applicants.</summary>
public sealed class SaveUsernameHandler(ICurrentRegistration caller, IRegistrationProfiles profiles,
    PublicNameCheck names)
{
    /// <summary>Uses the same normalization rules as suggestions and availability checks.</summary>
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

        return await names.AllowsAsync(candidate, cancellationToken)
            ? await profiles.SaveUsernameAsync(access, candidate, cancellationToken)
            : new ProfileResult.NameNotAllowed();
    }
}
