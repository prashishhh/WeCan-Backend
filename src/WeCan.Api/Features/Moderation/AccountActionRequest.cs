using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation;

/// <summary>A warning or a ban.</summary>
/// <param name="Rule">The broken rule, which the person is told: harassment, impersonation, scam, unsafe_activity, objectionable_content, under_age, child_abuse or threat.</param>
/// <param name="Reason">Why, up to 500 characters. It is kept on record for the team, and the person never sees it.</param>
/// <param name="CaseId">The report case it answers. An open one is closed with it. Null when there is none.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AccountActionRequest([property: JsonRequired] string Rule,
    [property: JsonRequired] string Reason, Guid? CaseId = null);
