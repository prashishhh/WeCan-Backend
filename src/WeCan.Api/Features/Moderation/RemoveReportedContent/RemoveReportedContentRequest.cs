using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.RemoveReportedContent;

/// <summary>Removing what a case is about.</summary>
/// <param name="Rule">The broken rule, which the person is told: harassment, impersonation, scam, unsafe_activity, objectionable_content, under_age, child_abuse or threat.</param>
/// <param name="Reason">Why, up to 500 characters. It is kept on record for the team.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RemoveReportedContentRequest([property: JsonRequired] string Rule,
    [property: JsonRequired] string Reason);
