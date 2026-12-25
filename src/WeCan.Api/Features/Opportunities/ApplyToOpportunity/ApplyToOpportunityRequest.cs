using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Opportunities.ApplyToOpportunity;

/// <summary>An application to a listing. The applicant is always the caller.</summary>
/// <param name="Introduction">What the person writes to the publisher, up to 200 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ApplyToOpportunityRequest(string? Introduction = null);
