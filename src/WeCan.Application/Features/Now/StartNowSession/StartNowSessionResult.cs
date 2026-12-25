namespace WeCan.Application.Features.Now.StartNowSession;

/// <summary>The outcome of starting a session. Contains no HTTP types.</summary>
public abstract record StartNowSessionResult
{
    private StartNowSessionResult() { }

    /// <summary>The session runs until its end time.</summary>
    public sealed record Started(Guid SessionId, DateTimeOffset EndsAt) : StartNowSessionResult;

    /// <summary>One of the choices is not valid. Holds its name. Nothing changed.</summary>
    public sealed record Invalid(string Field) : StartNowSessionResult;

    /// <summary>The note holds a phone number, an email address or a link. Nothing changed.</summary>
    public sealed record ContactDetails : StartNowSessionResult;

    /// <summary>The note holds a banned word. Nothing changed.</summary>
    public sealed record TextNotAllowed : StartNowSessionResult;

    /// <summary>A session of the caller runs already, maybe from another phone. Nothing changed.</summary>
    public sealed record AlreadyActive(Guid SessionId) : StartNowSessionResult;

    /// <summary>The caller has to finish their setup first. Holds the codes of the empty fields.</summary>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : StartNowSessionResult;

    /// <summary>The caller has to appear to others first (decision C13). Nothing changed.</summary>
    public sealed record CallerHidden : StartNowSessionResult;

    /// <summary>WE CAN NOW is switched off.</summary>
    public sealed record NotFound : StartNowSessionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : StartNowSessionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : StartNowSessionResult;
}
