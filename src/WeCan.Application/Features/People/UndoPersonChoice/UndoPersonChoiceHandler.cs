using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.PersonChoices;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.People.UndoPersonChoice;

/// <summary>Takes back what the caller chose about a card, so the card can come again.</summary>
/// <remarks>The answer is the same whether there was a choice or not, and whoever the person is.</remarks>
public sealed class UndoPersonChoiceHandler(ICurrentCaller caller, IFeatureSwitches switches, IPersonChoices choices)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="otherId">The person on the card.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<UndoPersonChoiceResult> HandleAsync(Guid otherId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new UndoPersonChoiceResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken))
            .IsSupersetOf([DiscoveryFeature.People, DiscoveryFeature.Swiping]))
        {
            return new UndoPersonChoiceResult.NotFound();
        }

        return await choices.UndoAsync(account.UserId, otherId, cancellationToken)
            ? new UndoPersonChoiceResult.Undone()
            : new UndoPersonChoiceResult.NotEligible();
    }
}
