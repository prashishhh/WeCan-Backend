namespace WeCan.Domain.Features.Opportunities;

/// <summary>The stable codes of listings in the contract.</summary>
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
}
