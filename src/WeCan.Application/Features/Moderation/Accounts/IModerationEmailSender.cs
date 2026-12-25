using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Moderation.Accounts;

/// <summary>Tells people by email what staff decided about their account.</summary>
public interface IModerationEmailSender
{
    /// <summary>Sends one notice. Returns whether the email provider accepted it; a failure is never retried.</summary>
    /// <param name="email">The account's confirmed address.</param>
    /// <param name="notice">What was decided.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendModerationNoticeAsync(string email, ModerationNotice notice, CancellationToken cancellationToken);
}

/// <summary>A decision that the person is told about. It never names a report, a reporter or a member of the team.</summary>
public abstract record ModerationNotice
{
    private ModerationNotice() { }

    /// <summary>The person was warned.</summary>
    public sealed record Warned(ReportReason Rule) : ModerationNotice;

    /// <summary>The person has to choose a new name.</summary>
    public sealed record NewNameRequired(NameKind Kind, ReportReason Rule) : ModerationNotice;

    /// <summary>The account is suspended until a time.</summary>
    public sealed record Suspended(ReportReason Rule, DateTimeOffset EndsAt) : ModerationNotice;

    /// <summary>The account is banned.</summary>
    public sealed record Banned(ReportReason Rule) : ModerationNotice;

    /// <summary>The suspension or ban is over.</summary>
    public sealed record RestrictionEnded : ModerationNotice;

    /// <summary>The team looked at an appeal, and the suspension or ban stays.</summary>
    public sealed record AppealRefused : ModerationNotice;
}
