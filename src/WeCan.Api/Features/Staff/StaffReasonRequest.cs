using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Staff;

/// <summary>Why a member of the team does this.</summary>
/// <param name="Reason">Up to 500 characters. It is kept on record.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StaffReasonRequest([property: JsonRequired] string Reason);
