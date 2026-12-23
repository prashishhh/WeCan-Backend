using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.SaveRegistrationConsents;

/// <summary>
/// Request body for <c>PUT /api/v1/registration/consents</c>: the complete set of the applicant's decisions.
/// Unknown fields are rejected, so no time, flag or account identifier can be supplied.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveRegistrationConsentsRequest([property: JsonRequired] IReadOnlyList<ConsentDecisionRequest> Decisions);

/// <summary>One decision about the document version the applicant was shown.</summary>
/// <param name="DocumentId">The document version identifier.</param>
/// <param name="Version">The version label shown to the applicant.</param>
/// <param name="Action"><c>accept</c> for terms or marketing, <c>acknowledge</c> for privacy, <c>decline</c> for marketing.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConsentDecisionRequest(
    [property: JsonRequired] Guid DocumentId,
    [property: JsonRequired] string Version,
    [property: JsonRequired] string Action);
