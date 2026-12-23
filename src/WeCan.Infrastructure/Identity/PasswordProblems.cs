using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Infrastructure.Identity;

/// <summary>Maps Identity's password error codes to the problems published in the API contract.</summary>
internal static class PasswordProblems
{
    /// <summary>
    /// Returns the published problem for the first password rule broken, or null when no password rule was broken.
    /// </summary>
    /// <param name="codes">The error codes Identity returned.</param>
    /// <exception cref="InvalidOperationException">
    /// The blocklist could not be read. Screening fails closed, so the password is neither accepted nor refused.
    /// </exception>
    public static PasswordProblem? From(IReadOnlySet<string> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        if (codes.Contains("PasswordScreeningUnavailable"))
        {
            throw new InvalidOperationException("Password screening is not configured.");
        }

        return codes switch
        {
            _ when codes.Contains("PasswordTooShort") => PasswordProblem.TooShort,
            _ when codes.Contains("PasswordTooLong") => PasswordProblem.TooLong,
            _ when codes.Contains("PasswordBlocked") => PasswordProblem.Blocked,
            _ when codes.Contains("InvalidPasswordEncoding") => PasswordProblem.Malformed,
            _ => null
        };
    }
}
