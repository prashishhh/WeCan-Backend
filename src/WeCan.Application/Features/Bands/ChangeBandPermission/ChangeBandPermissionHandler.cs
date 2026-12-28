using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;

namespace WeCan.Application.Features.Bands.ChangeBandPermission;

/// <summary>Gives or withdraws one of the two permissions a band needs.</summary>
public sealed class ChangeBandPermissionHandler(ICurrentCaller caller, IBands bands, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The decision.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(ChangeBandPermissionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        if (BandConsentCodes.Parse(command.Type) is not { } permission)
        {
            return new Refusal.NotFound();
        }

        if (command.Given is not { } given)
        {
            return new Refusal.Invalid("given");
        }

        if (!given)
        {
            await bands.WithdrawAsync(account.UserId, permission, clock.GetUtcNow(), cancellationToken);
            return null;
        }

        return command.DocumentId is { } document
            ? await bands.GiveAsync(account.UserId, permission, document, clock.GetUtcNow(), cancellationToken)
            : new Refusal.Invalid("documentId");
    }
}
