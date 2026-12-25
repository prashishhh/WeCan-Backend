namespace WeCan.Application.Features.Registration;

/// <summary>Publicly safe outcomes shared by the protected profile steps. No private name or birthday is returned.</summary>
public abstract record ProfileResult
{
    private ProfileResult() { }

    public sealed record VerificationRequired : ProfileResult;
    public sealed record Invalid : ProfileResult;
    /// <summary>The name holds a banned word or looks like WeCan's own team.</summary>
    public sealed record NameNotAllowed : ProfileResult;
    public sealed record AgeIneligible : ProfileResult;
    public sealed record StepRequired : ProfileResult;
    public sealed record UsernameUnavailable : ProfileResult;
    public sealed record DetailsSaved(bool HasUsername) : ProfileResult;
    public sealed record Availability(string Username, bool Available) : ProfileResult;
    public sealed record Suggestions(IReadOnlyList<string> Usernames) : ProfileResult;
    public sealed record UsernameSaved(string Username) : ProfileResult;
}
