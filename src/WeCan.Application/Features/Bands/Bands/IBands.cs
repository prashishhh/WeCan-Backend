using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;

namespace WeCan.Application.Features.Bands.Bands;

/// <summary>The band of each person, the permissions it needs and everything it brought.</summary>
/// <remarks>
/// Giving a permission and connecting a band need an active account of an adult. Withdrawing, disconnecting and deleting
/// always work, because a person can take their health data back whatever the state of their account.
/// </remarks>
public interface IBands
{
    /// <summary>The permissions and the band of a person, or null when the account may not use a band.</summary>
    Task<BandState?> ReadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Records that the person accepted the current document of a permission. Null when it was done.</summary>
    Task<Refusal?> GiveAsync(Guid userId, BandConsent permission, Guid documentId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Withdraws a permission and disconnects the band, so nothing more is saved. The readings stay.</summary>
    Task WithdrawAsync(Guid userId, BandConsent permission, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Connects a band when both permissions are given. Null when it was done.</summary>
    Task<Refusal?> ConnectAsync(Guid userId, ConnectingBand band, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Disconnects the band, so nothing more is saved. The permissions and the readings stay.</summary>
    Task DisconnectAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Deletes everything about the band and withdraws both permissions.</summary>
    Task DeleteAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>What a person allowed, and the band they connected.</summary>
/// <param name="Permissions">Every permission, in the order the app asks for them.</param>
/// <param name="Connection">The band, or null when none is connected.</param>
public sealed record BandState(IReadOnlyList<BandPermissionState> Permissions, ConnectedBand? Connection);

/// <summary>One permission of a person.</summary>
/// <param name="Permission">The permission.</param>
/// <param name="GivenAt">When it was given, or null while it is not.</param>
/// <param name="NeedsRenewal">It was given, and a newer document has been published since.</param>
/// <param name="Document">The document in force, or null when none is published.</param>
public sealed record BandPermissionState(BandConsent Permission, DateTimeOffset? GivenAt, bool NeedsRenewal,
    BandDocument? Document)
{
    /// <summary>The stable code of <see cref="Permission"/>.</summary>
    public string Type => BandConsentCodes.Code(Permission);
}

/// <summary>A published document that explains a permission.</summary>
/// <param name="Id">What the app sends back when the person accepts it.</param>
/// <param name="Version">Its version.</param>
/// <param name="Url">Where it can be read.</param>
public sealed record BandDocument(Guid Id, string Version, Uri Url);

/// <summary>A band that the app wants to connect.</summary>
/// <param name="ConnectionId">
/// Chosen by the app for this pairing, so that a repeated request connects nothing twice. It says nothing about the
/// hardware.
/// </param>
/// <param name="Model">The model.</param>
/// <param name="FirmwareVersion">The firmware version, or null when the band did not report one.</param>
public sealed record ConnectingBand(Guid ConnectionId, string Model, string? FirmwareVersion);

/// <summary>A connected band.</summary>
/// <param name="ConnectionId">The pairing it belongs to.</param>
/// <param name="Model">The model.</param>
/// <param name="FirmwareVersion">The firmware version, or null when the band did not report one.</param>
/// <param name="ConnectedAt">When it was connected.</param>
/// <param name="LastSavedAt">When readings of it last arrived, or null when none have.</param>
public sealed record ConnectedBand(Guid ConnectionId, string Model, string? FirmwareVersion,
    DateTimeOffset ConnectedAt, DateTimeOffset? LastSavedAt);
