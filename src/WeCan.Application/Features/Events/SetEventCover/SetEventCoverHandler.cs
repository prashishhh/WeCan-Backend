using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Images;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Events.SetEventCover;

/// <summary>Gives an event a new cover.</summary>
public sealed class SetEventCoverHandler(FeatureGate gate, CoverChange covers)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="eventId">The event.</param>
    /// <param name="file">The picture as the phone sent it.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<CoverResult> HandleAsync(Guid eventId, IUploadedFile file, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Events, cancellationToken);
        return entry.Refusal is { } refusal
            ? new CoverResult.Refused(refusal)
            : await covers.AddAsync(entry.UserId, new CoverSubject(PhotoPurpose.EventCover, eventId), file,
                cancellationToken);
    }
}
