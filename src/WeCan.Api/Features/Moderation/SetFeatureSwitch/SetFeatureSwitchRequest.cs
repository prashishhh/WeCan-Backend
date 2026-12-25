using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Moderation.SetFeatureSwitch;

/// <summary>Opens or closes a feature for everybody.</summary>
/// <param name="IsOn">Whether people can use it from now on.</param>
/// <param name="Confirm">The code of the feature again, typed by the manager.</param>
/// <param name="Reason">Why, up to 500 characters. Only the team reads it.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetFeatureSwitchRequest(
    [property: JsonRequired] bool IsOn,
    [property: JsonRequired] string Confirm,
    [property: JsonRequired] string Reason);
