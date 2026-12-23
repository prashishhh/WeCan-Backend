namespace WeCan.Application.Features.Registration.CompleteRegistration;

/// <summary>Why a password was refused. The rules themselves are public and never depend on the account.</summary>
public enum PasswordProblem
{
    /// <summary>Fewer than 15 Unicode characters.</summary>
    TooShort = 1,

    /// <summary>More than 128 Unicode characters.</summary>
    TooLong = 2,

    /// <summary>Found on the list of common or leaked passwords.</summary>
    Blocked = 3,

    /// <summary>Contains text that is not valid Unicode.</summary>
    Malformed = 4
}
