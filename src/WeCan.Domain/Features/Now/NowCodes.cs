namespace WeCan.Domain.Features.Now;

/// <summary>The stable codes of WE CAN NOW outside the database.</summary>
public static class NowCodes
{
    /// <summary>The audience with exactly this code, or null for any other text.</summary>
    public static NowAudience? ParseAudience(string? code) => code switch
    {
        "nearby" => NowAudience.Nearby,
        "connections" => NowAudience.Connections,
        _ => null
    };

    /// <summary>The stable code of an audience.</summary>
    public static string Code(NowAudience audience) => audience switch
    {
        NowAudience.Nearby => "nearby",
        NowAudience.Connections => "connections",
        _ => throw new ArgumentOutOfRangeException(nameof(audience), audience, "Unknown audience.")
    };

    /// <summary>The stable code of a session's state.</summary>
    public static string Code(NowStatus status) => status switch
    {
        NowStatus.Active => "active",
        NowStatus.Matched => "matched",
        NowStatus.Paused => "paused",
        NowStatus.Ended => "ended",
        NowStatus.Expired => "expired",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown session state.")
    };

    /// <summary>The stable code of an invitation's state.</summary>
    public static string Code(NowInvitationStatus status) => status switch
    {
        NowInvitationStatus.Pending => "pending",
        NowInvitationStatus.Accepted => "accepted",
        NowInvitationStatus.Declined => "declined",
        NowInvitationStatus.Cancelled => "cancelled",
        NowInvitationStatus.Expired => "expired",
        NowInvitationStatus.Released => "released",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown invitation state.")
    };
}
