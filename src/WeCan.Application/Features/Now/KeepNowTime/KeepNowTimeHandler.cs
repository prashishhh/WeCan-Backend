using WeCan.Application.Features.Now.Sessions;

namespace WeCan.Application.Features.Now.KeepNowTime;

/// <summary>Closes the sessions whose time is over and tells the publishers of those that are about to end.</summary>
public sealed class KeepNowTimeHandler(INowSessions sessions, TimeProvider clock)
{
    /// <summary>Runs once, and returns how many sessions were handled.</summary>
    public Task<int> HandleAsync(CancellationToken cancellationToken) =>
        sessions.KeepTimeAsync(clock.GetUtcNow(), cancellationToken);
}
