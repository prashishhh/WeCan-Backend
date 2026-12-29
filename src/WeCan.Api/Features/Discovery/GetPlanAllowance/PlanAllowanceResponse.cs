using WeCan.Application.Features.Discovery.GetPlanAllowance;

namespace WeCan.Api.Features.Discovery.GetPlanAllowance;

/// <summary>What the caller can still plan.</summary>
/// <param name="Activities">New activities. Null while Activities is switched off.</param>
/// <param name="Events">New events. Null while Events is switched off.</param>
/// <param name="Opportunities">New opportunities. Null while Opportunities is switched off.</param>
public sealed record PlanAllowanceResponse(ActivityAllowanceResponse? Activities, EventAllowanceResponse? Events,
    OpportunityAllowanceResponse? Opportunities)
{
    /// <summary>Maps the application's answer to the contract.</summary>
    internal static PlanAllowanceResponse From(OwnPlanAllowance own) => new(
        own.Activities is { } activities ? new ActivityAllowanceResponse(activities.Left, activities.NextAt) : null,
        own.Events is { } events
            ? new EventAllowanceResponse(events.Events.Left, events.Events.NextAt, events.NeedsCheck)
            : null,
        own.Opportunities is { } opportunities
            ? new OpportunityAllowanceResponse(opportunities.Left, opportunities.NextAt)
            : null);
}

/// <summary>How many new activities the caller can make now.</summary>
/// <param name="Left">0 to 5. Each new one counts for 24 hours, also a draft and a cancelled one.</param>
/// <param name="NextAt">When the next one is possible, in UTC, while left is 0. Otherwise null.</param>
public sealed record ActivityAllowanceResponse(int Left, DateTimeOffset? NextAt);

/// <summary>How many new events the caller can make now.</summary>
/// <param name="Left">0 to 3. Each new one counts for 24 hours, also a draft and a cancelled one.</param>
/// <param name="NextAt">When the next one is possible, in UTC, while left is 0. Otherwise null.</param>
/// <param name="NeedsCheck">Whether staff look at the next published one before others see it.</param>
public sealed record EventAllowanceResponse(int Left, DateTimeOffset? NextAt, bool NeedsCheck);

/// <summary>How many new opportunities the caller can make now. Staff look at every one before others see it.</summary>
/// <param name="Left">0 to 3. Each new one counts for 24 hours, also a draft and a closed one.</param>
/// <param name="NextAt">When the next one is possible, in UTC, while left is 0. Otherwise null.</param>
public sealed record OpportunityAllowanceResponse(int Left, DateTimeOffset? NextAt);
