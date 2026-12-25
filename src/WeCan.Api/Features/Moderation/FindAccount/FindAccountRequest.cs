using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.FindAccount;

/// <summary>What to search an account by. It travels in the body, so no address or number reaches an access log.</summary>
/// <param name="Query">A whole username, email address, or phone number with its country code.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FindAccountRequest([property: JsonRequired] string Query);
