using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.SavePersonalDetails;

/// <summary>Explicit name choices and ISO calendar birth date. No draft identifier or eligibility flag is accepted.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SavePersonalDetailsRequest(
    [property: JsonRequired] string FullName,
    [property: JsonRequired] string DisplayName,
    [property: JsonRequired] DateOnly DateOfBirth)
{
    public override string ToString() => nameof(SavePersonalDetailsRequest);
}
