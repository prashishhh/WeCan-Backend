using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.PersonChoices;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;

namespace WeCan.Application.Features.People.ChoosePerson;

/// <summary>Saves what the caller decided about a card: they would like to connect, or not now.</summary>
/// <remarks>
/// The other person is never told, until both want to connect. The limits count every attempt, also one that is taken back
/// later, so nobody can go through everybody to see who chose them.
/// </remarks>
public sealed class ChoosePersonHandler(ICurrentCaller caller, IFeatureSwitches switches, IPersonChoices choices,
    ISharedRateLimits limits, TimeProvider clock)
{
    private static readonly SharedLimit Choices =
        new("people-choices", PersonChoiceRules.ChoicesPerWindow, PersonChoiceRules.Window);

    private static readonly SharedLimit Connects =
        new("people-connects", PersonChoiceRules.ConnectsPerWindow, PersonChoiceRules.Window);

    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="otherId">The person on the card.</param>
    /// <param name="code">The code of the choice.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<ChoosePersonResult> HandleAsync(Guid otherId, string? code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ChoosePersonResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken))
            .IsSupersetOf([DiscoveryFeature.People, DiscoveryFeature.Swiping]))
        {
            return new ChoosePersonResult.NotFound();
        }

        if (PersonChoiceRules.Parse(code) is not { } choice || otherId == account.UserId)
        {
            return new ChoosePersonResult.Invalid();
        }

        var partition = account.UserId.ToString("D");
        if (await limits.TryAcquireAsync(Choices, partition, cancellationToken) is { } wait)
        {
            return new ChoosePersonResult.LimitReached(wait);
        }

        if (choice is PersonChoice.Connect
            && await limits.TryAcquireAsync(Connects, partition, cancellationToken) is { } longer)
        {
            return new ChoosePersonResult.LimitReached(longer);
        }

        return await choices.ChooseAsync(account.UserId, otherId, choice, clock.GetUtcNow(), cancellationToken) switch
        {
            ChoiceSaving.Saved => new ChoosePersonResult.Saved(),
            ChoiceSaving.Connected connected =>
                new ChoosePersonResult.Connected(connected.ConnectionId, connected.ConversationId),
            ChoiceSaving.AlreadyConnected connected => new ChoosePersonResult.AlreadyConnected(connected.ConnectionId),
            ChoiceSaving.RequestWaiting waiting =>
                new ChoosePersonResult.RequestWaiting(waiting.RequestId, waiting.IsSent),
            ChoiceSaving.CallerHidden => new ChoosePersonResult.CallerHidden(),
            ChoiceSaving.NotFound => new ChoosePersonResult.NotFound(),
            ChoiceSaving.NotEligible => new ChoosePersonResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected choice outcome.")
        };
    }
}
