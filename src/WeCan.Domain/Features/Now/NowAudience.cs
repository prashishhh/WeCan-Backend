namespace WeCan.Domain.Features.Now;

/// <summary>Who sees a session (decision C14). Values match <c>now_sessions.audience</c> and are never renumbered.</summary>
public enum NowAudience
{
    /// <summary>People in the same city or municipality who finished their setup and share an intent.</summary>
    Nearby = 1,

    /// <summary>Only the publisher's connections, wherever they are.</summary>
    Connections = 2
}
