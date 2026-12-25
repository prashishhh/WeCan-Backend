namespace WeCan.Application.Features.Safety.ReportContent;

/// <summary>The outcome of reporting something. Contains no HTTP types.</summary>
public abstract record ReportContentResult
{
    private ReportContentResult() { }

    /// <summary>Staff will see the report.</summary>
    public sealed record Reported(Guid ReportId) : ReportContentResult;

    /// <summary>The kind of thing is unknown, or the caller named their own profile. Nothing was recorded.</summary>
    public sealed record InvalidTarget : ReportContentResult;

    /// <summary>The reason is unknown or does not fit the reported thing. Nothing was recorded.</summary>
    public sealed record InvalidReason : ReportContentResult;

    /// <summary>The note is too long or holds characters that cannot be shown. Nothing was recorded.</summary>
    public sealed record InvalidNote : ReportContentResult;

    /// <summary>The reported thing does not exist. Nothing was recorded.</summary>
    public sealed record NotFound : ReportContentResult;

    /// <summary>The person sent too many reports. Nothing was recorded.</summary>
    public sealed record LimitReached(TimeSpan RetryAfter) : ReportContentResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ReportContentResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ReportContentResult;
}
