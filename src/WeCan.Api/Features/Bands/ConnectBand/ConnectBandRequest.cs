using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Bands.ConnectBand;

/// <summary>The band the app paired with.</summary>
/// <param name="ConnectionId">A new UUID for each pairing. The same one again is the same pairing.</param>
/// <param name="Model">The model: hk50.</param>
/// <param name="FirmwareVersion">The firmware version, when the band reports one.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConnectBandRequest(Guid? ConnectionId = null, string? Model = null, string? FirmwareVersion = null);
