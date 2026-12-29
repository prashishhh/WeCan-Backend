using WeCan.Application.Features.Plans;

namespace WeCan.Application.Features.Discovery.GetPlanAllowance;

/// <summary>What a person can still plan. A part is null while its feature is switched off.</summary>
/// <param name="Activities">New activities.</param>
/// <param name="Events">New events.</param>
/// <param name="Opportunities">New opportunities.</param>
public sealed record OwnPlanAllowance(PlanAllowance? Activities, EventAllowance? Events,
    PlanAllowance? Opportunities);
