namespace WeCan.Api.Features.Moderation.DecideAppeal;

/// <summary>The answer of the team to an appeal.</summary>
/// <param name="Accept">True ends the suspension or ban. False keeps it.</param>
/// <param name="Reason">Why, up to 500 characters. Only the team reads it.</param>
public sealed record DecideAppealRequest(bool? Accept, string? Reason);
