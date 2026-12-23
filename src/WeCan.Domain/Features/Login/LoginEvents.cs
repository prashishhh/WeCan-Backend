namespace WeCan.Domain.Features.Login;

/// <summary>
/// Security event types recorded by sign-in. An event holds only its type, its time and, when an account was
/// identified, the account identifier. Addresses, passwords and network addresses are never recorded.
/// </summary>
public static class LoginEvents
{
    /// <summary>The password was correct and the account active. A sign-in code was issued.</summary>
    public const string Succeeded = "login.succeeded";

    /// <summary>The email address or password was wrong. Holds the account identifier when the address exists.</summary>
    public const string Failed = "login.failed";

    /// <summary>The password was correct, but the account may not sign in, for example while suspended.</summary>
    public const string Refused = "login.refused";

    /// <summary>The attempt was refused by a sign-in limit before the password was checked.</summary>
    public const string Limited = "login.limited";
}
