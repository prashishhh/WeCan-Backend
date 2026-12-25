using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Moderation.Accounts;

/// <summary>Ends the suspensions whose time has come and tells the people.</summary>
/// <remarks>It runs every hour with the other tidying, so an account can be used at most an hour later than promised.</remarks>
public sealed class RestrictionCleanup(IAccountRestrictions restrictions, IModerationEmailSender emails,
    TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "suspensions";

    /// <inheritdoc />
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var ended = await restrictions.EndDueAsync(clock.GetUtcNow(), cancellationToken);
        foreach (var suspension in ended)
        {
            // Committed: the notice goes out even when the server is stopping.
            if (suspension.Email is { } email)
            {
                await emails.SendModerationNoticeAsync(email, new ModerationNotice.RestrictionEnded(),
                    CancellationToken.None);
            }
        }

        return ended.Count;
    }
}
