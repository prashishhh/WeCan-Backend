namespace WeCan.Api.Features.Activities.JoinActivity;

/// <summary>Whether the caller takes part now.</summary>
/// <param name="Status">accepted, or pending while the host has to answer.</param>
public sealed record JoinActivityResponse(string Status);
