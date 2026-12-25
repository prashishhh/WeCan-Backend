using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.RequestSignUpReview;

/// <summary>Request body for <c>POST /api/v1/registration/review</c>. Unknown fields are rejected.</summary>
/// <param name="Explanation">What the team should know, up to 1,000 characters. Only the team reads it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequestSignUpReviewRequest(string? Explanation)
{
    /// <summary>Keeps the words of the person out of any log line that formats the request.</summary>
    public override string ToString() => nameof(RequestSignUpReviewRequest);
}
