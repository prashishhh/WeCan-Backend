using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Bands.DeleteBandData;

/// <summary>Deletes everything the band brought, and forgets the band and both permissions.</summary>
public sealed class DeleteBandDataHandler(ICurrentCaller caller, IBands bands, TimeProvider clock)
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

        await bands.DeleteAsync(account.UserId, clock.GetUtcNow(), cancellationToken);
        return null;
    }
}
