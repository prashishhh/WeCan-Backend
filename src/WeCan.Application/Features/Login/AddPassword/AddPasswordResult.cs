using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Application.Features.Login.AddPassword;

/// <summary>The outcome of adding a password to the caller's account. Contains no HTTP types.</summary>
public abstract record AddPasswordResult
{
    private AddPasswordResult() { }

    /// <summary>The account now has a password as well as its Google or Apple sign-in.</summary>
    public sealed record Added : AddPasswordResult;

    /// <summary>The calling device signed in too long ago and must sign in again first. Nothing changed.</summary>
    public sealed record RecentSignInRequired : AddPasswordResult;

    /// <summary>The account already has a password. Nothing changed.</summary>
    public sealed record AlreadySet : AddPasswordResult;

    /// <summary>The account has no email address or phone number to sign in with. Nothing changed.</summary>
    public sealed record NoSignInContact : AddPasswordResult;

    /// <summary>The password breaks a sign-up rule. Nothing changed.</summary>
    public sealed record Rejected(PasswordProblem Problem) : AddPasswordResult;

    /// <summary>The caller is not an active WeCan account. Nothing changed.</summary>
    public sealed record Forbidden : AddPasswordResult;
}
