namespace WeCan.Domain.Features.Safety;

/// <summary>The stable codes that name report reasons and targets outside the database.</summary>
public static class ReportCodes
{
    /// <summary>The reason with exactly this code, or null for any other text.</summary>
    public static ReportReason? ParseReason(string? code) => code switch
    {
        "harassment" => ReportReason.Harassment,
        "impersonation" => ReportReason.Impersonation,
        "scam" => ReportReason.Scam,
        "unsafe_activity" => ReportReason.UnsafeActivity,
        "objectionable_content" => ReportReason.ObjectionableContent,
        "incorrect_place_data" => ReportReason.IncorrectPlaceData,
        _ => null
    };

    /// <summary>The kind of target with exactly this code, or null for any other text.</summary>
    public static ReportTarget? ParseTarget(string? code) => code switch
    {
        "profile" => ReportTarget.Profile,
        "connection_request" => ReportTarget.ConnectionRequest,
        "message" => ReportTarget.Message,
        _ => null
    };
}
