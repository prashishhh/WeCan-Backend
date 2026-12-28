using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Bands.DisconnectBand;

/// <summary>Disconnects the caller's band. What it brought stays.</summary>
public sealed class DisconnectBandHandler(ICurrentCaller caller, IBands bands)
{
    /// <summary>Runs the operation for the current caller. Doing it again changes nothing.</summary>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        await bands.DisconnectAsync(account.UserId, cancellationToken);
        return null;
    }
}
