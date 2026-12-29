namespace WeCan.Domain.Features.Plans;

/// <summary>What changed in an activity or event, for the people who take part. The numbers are stored.</summary>
[Flags]
public enum PlanChanges
{
    /// <summary>Nothing that anybody is told about.</summary>
    None = 0,

    /// <summary>The start or the end.</summary>
    Time = 1,

    /// <summary>The area, the meeting place or the venue.</summary>
    Place = 2,

    /// <summary>The online link.</summary>
    Link = 4,

    /// <summary>The title, the description or the category.</summary>
    Details = 8
}

/// <summary>The stable codes of <see cref="PlanChanges"/>.</summary>
public static class PlanChangeCodes
{
    private static readonly (PlanChanges Change, string Code)[] All =
    [
        (PlanChanges.Time, "time"), (PlanChanges.Place, "place"), (PlanChanges.Link, "link"),
        (PlanChanges.Details, "details")
    ];

    /// <summary>The codes of everything that changed, always in the same order.</summary>
    public static IReadOnlyList<string> Codes(PlanChanges changes) =>
        [.. All.Where(item => changes.HasFlag(item.Change)).Select(item => item.Code)];
}
