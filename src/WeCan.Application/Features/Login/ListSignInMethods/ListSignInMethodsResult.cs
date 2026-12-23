namespace WeCan.Application.Features.Login.ListSignInMethods;

/// <summary>The outcome of listing sign-in methods.</summary>
public abstract record ListSignInMethodsResult
{
    private ListSignInMethodsResult() { }

    /// <summary>The account's sign-in methods.</summary>
    /// <param name="HasPassword">Whether the account has a password.</param>
    /// <param name="Providers">The linked providers by API name, <c>google</c> then <c>apple</c>.</param>
    public sealed record Found(bool HasPassword, IReadOnlyList<string> Providers) : ListSignInMethodsResult;

    /// <summary>The caller has no WeCan account token, or the account is not active.</summary>
    public sealed record Forbidden : ListSignInMethodsResult;
}
