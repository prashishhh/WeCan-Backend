namespace WeCan.Api.Features.Bands;

/// <summary>Whether this server serves fitness bands. Off unless <c>Band:Enabled</c> is true.</summary>
/// <param name="IsOn">True when the routes answer.</param>
internal sealed record BandSwitch(bool IsOn);
