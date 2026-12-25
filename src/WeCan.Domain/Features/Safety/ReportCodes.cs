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
        "under_age" => ReportReason.UnderAge,
        "self_harm" => ReportReason.SelfHarm,
        "child_abuse" => ReportReason.ChildAbuse,
        "threat" => ReportReason.Threat,
        _ => null
    };

    /// <summary>The kind of target with exactly this code, or null for any other text.</summary>
    public static ReportTarget? ParseTarget(string? code) => code switch
    {
        "profile" => ReportTarget.Profile,
        "connection_request" => ReportTarget.ConnectionRequest,
        "message" => ReportTarget.Message,
        "photo" => ReportTarget.Photo,
        "now_session" => ReportTarget.NowSession,
        "now_invitation" => ReportTarget.NowInvitation,
        "activity" => ReportTarget.Activity,
        "community" => ReportTarget.Community,
        "community_post" => ReportTarget.CommunityPost,
        "community_reply" => ReportTarget.CommunityReply,
        "event" => ReportTarget.Event,
        "place" => ReportTarget.Place,
        "opportunity" => ReportTarget.Opportunity,
        "opportunity_application" => ReportTarget.OpportunityApplication,
        _ => null
    };

    /// <summary>The stable code of a reason.</summary>
    public static string Code(ReportReason reason) => reason switch
    {
        ReportReason.Harassment => "harassment",
        ReportReason.Impersonation => "impersonation",
        ReportReason.Scam => "scam",
        ReportReason.UnsafeActivity => "unsafe_activity",
        ReportReason.ObjectionableContent => "objectionable_content",
        ReportReason.IncorrectPlaceData => "incorrect_place_data",
        ReportReason.UnderAge => "under_age",
        ReportReason.SelfHarm => "self_harm",
        ReportReason.ChildAbuse => "child_abuse",
        ReportReason.Threat => "threat",
        _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Unknown report reason.")
    };

    /// <summary>The stable code of a kind of target.</summary>
    public static string Code(ReportTarget target) => target switch
    {
        ReportTarget.Profile => "profile",
        ReportTarget.ConnectionRequest => "connection_request",
        ReportTarget.Message => "message",
        ReportTarget.Photo => "photo",
        ReportTarget.NowSession => "now_session",
        ReportTarget.NowInvitation => "now_invitation",
        ReportTarget.Activity => "activity",
        ReportTarget.Community => "community",
        ReportTarget.CommunityPost => "community_post",
        ReportTarget.CommunityReply => "community_reply",
        ReportTarget.Event => "event",
        ReportTarget.Place => "place",
        ReportTarget.Opportunity => "opportunity",
        ReportTarget.OpportunityApplication => "opportunity_application",
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unknown report target.")
    };
}
