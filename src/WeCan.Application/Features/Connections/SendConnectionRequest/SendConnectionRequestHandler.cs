using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Connections.SendConnectionRequest;

/// <summary>Asks another person to connect. No chat opens until that person accepts.</summary>
public sealed class SendConnectionRequestHandler(ICurrentCaller caller, IFeatureSwitches switches,
    IPublicTextFilter filter, IConnections connections, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="otherId">The person to ask.</param>
    /// <param name="introduction">Optional words for them.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<SendConnectionRequestResult> HandleAsync(Guid otherId, string? introduction,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SendConnectionRequestResult.Forbidden();
        }

        if (!(await switches.OnAsync(cancellationToken)).Contains(DiscoveryFeature.People))
        {
            return new SendConnectionRequestResult.NotFound();
        }

        if (otherId == account.UserId)
        {
            return new SendConnectionRequestResult.Oneself();
        }

        // An empty introduction is none, not a wrong one.
        var words = string.IsNullOrWhiteSpace(introduction) ? null : Introduction.TryCreate(introduction);
        if (words is null && !string.IsNullOrWhiteSpace(introduction))
        {
            return new SendConnectionRequestResult.InvalidIntroduction();
        }

        if (words?.HasContactDetails() == true)
        {
            return new SendConnectionRequestResult.ContactDetails();
        }

        if (words is not null && !await filter.AllowsAsync(words.Value, cancellationToken))
        {
            return new SendConnectionRequestResult.TextNotAllowed();
        }

        return await connections.SendAsync(account.UserId, otherId, words, clock.GetUtcNow(), cancellationToken) switch
        {
            RequestSending.Sent sent => new SendConnectionRequestResult.Sent(sent.RequestId, sent.ExpiresAt),
            RequestSending.AlreadyWaiting waiting =>
                new SendConnectionRequestResult.AlreadyWaiting(waiting.RequestId, waiting.Direction),
            RequestSending.AlreadyConnected connected =>
                new SendConnectionRequestResult.AlreadyConnected(connected.ConnectionId),
            RequestSending.CallerHidden => new SendConnectionRequestResult.CallerHidden(),
            RequestSending.NotFound => new SendConnectionRequestResult.NotFound(),
            RequestSending.TooSoon => new SendConnectionRequestResult.TooSoon(),
            RequestSending.LimitReached limit => new SendConnectionRequestResult.LimitReached(limit.RetryAfter),
            RequestSending.NotEligible => new SendConnectionRequestResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected request outcome.")
        };
    }
}
