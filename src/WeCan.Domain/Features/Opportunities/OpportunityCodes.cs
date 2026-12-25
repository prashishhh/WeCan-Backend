namespace WeCan.Domain.Features.Opportunities;

/// <summary>The stable codes of listings and applications in the contract.</summary>
public static class OpportunityCodes
{
    /// <summary>Finds the arrangement that a code stands for, or null.</summary>
    public static WorkArrangement? ParseArrangement(string? code) => code switch
    {
        "in_person" => WorkArrangement.InPerson,
        "remote" => WorkArrangement.Remote,
        "both" => WorkArrangement.Both,
        _ => null
    };

    /// <summary>The stable code of an arrangement.</summary>
    public static string Code(WorkArrangement arrangement) => arrangement switch
    {
        WorkArrangement.InPerson => "in_person",
        WorkArrangement.Remote => "remote",
        WorkArrangement.Both => "both",
        _ => throw new ArgumentOutOfRangeException(nameof(arrangement), arrangement, "Unknown arrangement.")
    };

    /// <summary>The stable code of a listing's state.</summary>
    public static string Code(OpportunityState state) => state switch
    {
        OpportunityState.Draft => "draft",
        OpportunityState.Waiting => "waiting_for_check",
        OpportunityState.Published => "published",
        OpportunityState.Closed => "closed",
        OpportunityState.Expired => "expired",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown listing state.")
    };

    /// <summary>
    /// Finds the applications that a publisher asks for: those that wait when nothing is given, and null for a code that
    /// is no list. Withdrawn ones are not listed.
    /// </summary>
    public static ApplicationState? ParseListed(string? code) => code switch
    {
        null or "pending" => ApplicationState.Pending,
        "accepted" => ApplicationState.Accepted,
        "declined" => ApplicationState.Declined,
        _ => null
    };

    /// <summary>The stable code of an application's state.</summary>
    public static string Code(ApplicationState state) => state switch
    {
        ApplicationState.Pending => "pending",
        ApplicationState.Accepted => "accepted",
        ApplicationState.Declined => "declined",
        ApplicationState.Withdrawn => "withdrawn",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown application state.")
    };
}
