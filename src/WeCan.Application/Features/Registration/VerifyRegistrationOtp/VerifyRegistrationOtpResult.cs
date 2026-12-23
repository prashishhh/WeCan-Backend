namespace WeCan.Application.Features.Registration.VerifyRegistrationOtp;

/// <summary>The outcome of a code check. Contains no HTTP types.</summary>
public abstract record VerifyRegistrationOtpResult
{
    private VerifyRegistrationOtpResult() { }

    /// <summary>The input is malformed. Nothing was checked or counted.</summary>
    public sealed record Invalid : VerifyRegistrationOtpResult;

    /// <summary>The code is wrong, expired, used, or out of attempts. Each case looks the same to the client.</summary>
    public sealed record InvalidOrExpiredCode : VerifyRegistrationOtpResult;

    /// <summary>The address belongs to an account. The person signs in or recovers access instead.</summary>
    public sealed record AccountExists : VerifyRegistrationOtpResult;

    /// <summary>The person may continue registration with the returned token.</summary>
    /// <param name="Resumed">True when an earlier verified draft for the same address continues.</param>
    /// <param name="RegistrationToken">The bearer token. Returned once and never stored.</param>
    /// <param name="TokenExpiresAt">When the token stops working.</param>
    /// <param name="DraftExpiresAt">When the draft and everything saved in it expire.</param>
    public sealed record Verified(bool Resumed, string RegistrationToken, DateTimeOffset TokenExpiresAt,
        DateTimeOffset DraftExpiresAt) : VerifyRegistrationOtpResult;
}
