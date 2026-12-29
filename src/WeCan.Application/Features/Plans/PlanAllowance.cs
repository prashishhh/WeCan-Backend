namespace WeCan.Application.Features.Plans;

/// <summary>How many new plans or listings of one kind a person can still make now.</summary>
/// <param name="Left">How many more fit within the last 24 hours. A cancelled draft counts as well.</param>
/// <param name="NextAt">When the next one is possible, while none is left. Otherwise null.</param>
public sealed record PlanAllowance(int Left, DateTimeOffset? NextAt);

/// <summary>How many new events a person can still make now, and what happens to the next one.</summary>
/// <param name="Events">How many are left.</param>
/// <param name="NeedsCheck">Whether staff look at the next one before others see it (decision C17).</param>
public sealed record EventAllowance(PlanAllowance Events, bool NeedsCheck);
