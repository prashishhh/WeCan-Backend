using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.ListOwnItems;

/// <summary>Lists what the caller takes part in, one type at a time.</summary>
public sealed class ListOwnItemsHandler(ICurrentCaller caller, FeatureGate gate, IEnumerable<IOwnItems> lists,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The list and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<Page<OwnItem>>> HandleAsync(ListOwnItemsCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (caller.GetIdentity() is not CallerIdentity.Account)
        {
            return new Outcome<Page<OwnItem>>.Refused(new Refusal.Forbidden());
        }

        if (OwnItemRules.Parse(command.Type) is not { } type || command.When is not (null or "current" or "past")
            || PageRequest.TryCreate(command.Cursor, command.Limit) is not { } page)
        {
            return new Outcome<Page<OwnItem>>.Refused(new Refusal.Invalid());
        }

        var entry = await gate.EnterAsync(OwnItemRules.Feature(type), cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<Page<OwnItem>>.Refused(refusal)
            : await lists.Single(list => list.Type == type)
                .ListAsync(entry.UserId, command.When is "past", command.NeedsAnswer, page, clock.GetUtcNow(),
                    cancellationToken);
    }
}
