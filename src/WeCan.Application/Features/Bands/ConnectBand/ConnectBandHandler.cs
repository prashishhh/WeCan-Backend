using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;

namespace WeCan.Application.Features.Bands.ConnectBand;

/// <summary>Connects one band to the caller's account.</summary>
public sealed class ConnectBandHandler(ICurrentCaller caller, IBands bands, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The band.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(ConnectBandCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        if (command.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
        {
            return new Refusal.Invalid("connectionId");
        }

        if (!BandRules.IsKnownModel(command.Model))
        {
            return new Refusal.Invalid("model");
        }

        if (command.FirmwareVersion is { } firmware && !BandRules.IsFirmwareVersion(firmware))
        {
            return new Refusal.Invalid("firmwareVersion");
        }

        return await bands.ConnectAsync(account.UserId,
            new ConnectingBand(connectionId, command.Model!, command.FirmwareVersion), clock.GetUtcNow(),
            cancellationToken);
    }
}
