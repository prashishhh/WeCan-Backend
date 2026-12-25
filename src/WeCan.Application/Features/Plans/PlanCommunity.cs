namespace WeCan.Application.Features.Plans;

/// <summary>The community that a plan belongs to, as a viewer who sees that community reads it.</summary>
/// <param name="Id">The community.</param>
/// <param name="Name">Its name.</param>
public sealed record PlanCommunity(Guid Id, string Name);
