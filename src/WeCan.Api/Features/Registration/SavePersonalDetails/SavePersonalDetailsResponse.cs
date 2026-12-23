namespace WeCan.Api.Features.Registration.SavePersonalDetails;

/// <summary>Confirms a successful save without echoing private details.</summary>
public sealed record SavePersonalDetailsResponse(string SavedStep, string NextStep);
