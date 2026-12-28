using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Bands.GetBand;

/// <summary>Shows what the caller allowed and which band is connected.</summary>
public sealed class GetBandHandler(ICurrentCaller caller, IBands bands)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<BandState>> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Outcome<BandState>.Refused(new Refusal.Forbidden());
        }

        return await bands.ReadAsync(account.UserId, cancellationToken) is { } state
            ? new Outcome<BandState>.Done(state)
            : new Outcome<BandState>.Refused(new Refusal.NotEligible());
    }
}
