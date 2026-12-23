using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration;

/// <summary>Scopes every profile operation to the authenticated draft and rechecks its credential.</summary>
public interface IRegistrationProfiles
{
    /// <summary>Saves the three details together without altering the selected username or draft expiry.</summary>
    Task<ProfileResult> SaveDetailsAsync(RegistrationAccess access, PersonalDetails details,
        CancellationToken cancellationToken);

    /// <summary>Removes the verified draft and its credentials without storing the submitted date or clearing quotas.</summary>
    Task<ProfileResult> EndIneligibleAttemptAsync(RegistrationAccess access, CancellationToken cancellationToken);

    /// <summary>Returns only the name needed for suggestions. Null indicates lost access.</summary>
    Task<DraftName?> ReadNameAsync(RegistrationAccess access, CancellationToken cancellationToken);

    /// <summary>Filters candidates in order without reserving them. Null indicates lost access.</summary>
    Task<UsernameOptions?> AvailableAsync(RegistrationAccess access, IReadOnlyList<Username> candidates,
        CancellationToken cancellationToken);

    /// <summary>Rechecks availability before recording a candidate. Account creation must check it again.</summary>
    Task<ProfileResult> SaveUsernameAsync(RegistrationAccess access, Username username,
        CancellationToken cancellationToken);
}

/// <summary>A null name means the applicant has yet to complete the personal details step.</summary>
public sealed class DraftName(string? fullName)
{
    public string? FullName { get; } = fullName;
}

/// <summary>Distinguishes missing personal details from an exhausted list of candidates.</summary>
public sealed record UsernameOptions(bool DetailsSaved, IReadOnlyList<string> Available);
