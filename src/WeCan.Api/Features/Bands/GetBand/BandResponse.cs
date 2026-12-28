using WeCan.Application.Features.Bands.Bands;

namespace WeCan.Api.Features.Bands.GetBand;

/// <summary>What the caller allowed, and their band.</summary>
/// <param name="Permissions">Both permissions, in the order to ask for them.</param>
/// <param name="Connection">The connected band, or null.</param>
public sealed record BandResponse(IReadOnlyList<BandPermissionResponse> Permissions, BandConnectionResponse? Connection)
{
    internal static BandResponse Of(BandState state) => new(
        [.. state.Permissions.Select(item => new BandPermissionResponse(item.Type,
            item.GivenAt is not null, item.GivenAt, item.NeedsRenewal,
            item.Document is { } document
                ? new BandDocumentResponse(document.Id, document.Version, document.Url)
                : null))],
        state.Connection is { } band
            ? new BandConnectionResponse(band.ConnectionId, band.Model, band.FirmwareVersion, band.ConnectedAt,
                band.LastSavedAt)
            : null);
}

/// <summary>One permission.</summary>
/// <param name="Type">health_data or band_collection.</param>
/// <param name="Given">Whether it is given now.</param>
/// <param name="GivenAt">When it was given.</param>
/// <param name="NeedsRenewal">It was given for an older document. The app shows the new one and asks again.</param>
/// <param name="Document">The document to show, or null when none is published.</param>
public sealed record BandPermissionResponse(string Type, bool Given, DateTimeOffset? GivenAt, bool NeedsRenewal,
    BandDocumentResponse? Document);

/// <summary>A document that explains a permission.</summary>
/// <param name="DocumentId">Sent back when the person accepts it.</param>
/// <param name="Version">Its version.</param>
/// <param name="Url">Where it can be read.</param>
public sealed record BandDocumentResponse(Guid DocumentId, string Version, Uri Url);

/// <summary>A connected band.</summary>
/// <param name="ConnectionId">The pairing, as the app named it.</param>
/// <param name="Model">The model.</param>
/// <param name="FirmwareVersion">The firmware version, or null.</param>
/// <param name="ConnectedAt">When it was connected.</param>
/// <param name="LastSavedAt">When readings of it last arrived, or null when none have.</param>
public sealed record BandConnectionResponse(Guid ConnectionId, string Model, string? FirmwareVersion,
    DateTimeOffset ConnectedAt, DateTimeOffset? LastSavedAt);
