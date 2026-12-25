namespace WeCan.Domain.Features.Safety;

/// <summary>Why something is reported. Values match <c>reports.reason</c> and are never renumbered.</summary>
public enum ReportReason
{
    /// <summary>Insults, threats or unwanted contact.</summary>
    Harassment = 1,

    /// <summary>Pretending to be another person or organization.</summary>
    Impersonation = 2,

    /// <summary>Asking for money, or another attempt to deceive.</summary>
    Scam = 3,

    /// <summary>A plan or act that puts people in danger.</summary>
    UnsafeActivity = 4,

    /// <summary>Text or an image that does not belong in WeCan.</summary>
    ObjectionableContent = 5,

    /// <summary>Wrong details of a place. Only a place can be reported for this.</summary>
    IncorrectPlaceData = 6,

    /// <summary>Somebody who seems to be under 18.</summary>
    UnderAge = 7,

    /// <summary>Somebody who may hurt themselves, or content that leads others to it. It is a call for help.</summary>
    SelfHarm = 8,

    /// <summary>Exploitation or abuse of a child.</summary>
    ChildAbuse = 9,

    /// <summary>A believable threat, or somebody in danger now.</summary>
    Threat = 10
}
