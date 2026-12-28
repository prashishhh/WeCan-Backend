namespace WeCan.Application.Features.Bands.ConnectBand;

/// <summary>The band that the app paired with, as the app sent it.</summary>
/// <param name="ConnectionId">Chosen by the app for this pairing.</param>
/// <param name="Model">The model, such as hk50.</param>
/// <param name="FirmwareVersion">The firmware version, when the band reports one.</param>
public sealed record ConnectBandCommand(Guid? ConnectionId, string? Model, string? FirmwareVersion);
