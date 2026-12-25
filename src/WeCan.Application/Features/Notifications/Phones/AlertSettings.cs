using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.Phones;

/// <summary>Which groups of alerts a person wants on their phones.</summary>
/// <param name="Messages">New chat messages.</param>
/// <param name="Requests">Others who ask to connect, to join or to be accepted.</param>
/// <param name="Invitations">Invitations by others.</param>
/// <param name="Answers">The answers to the person's own requests.</param>
/// <param name="Changes">Changed and cancelled plans.</param>
/// <param name="Reminders">The reminder before a plan starts.</param>
public sealed record AlertSettings(bool Messages, bool Requests, bool Invitations, bool Answers, bool Changes,
    bool Reminders)
{
    /// <summary>What counts until a person changes it: everything. The phone asks for permission first.</summary>
    public static AlertSettings Everything { get; } = new(true, true, true, true, true, true);

    /// <summary>Whether a group is switched on.</summary>
    public bool Allows(AlertGroup group) => group switch
    {
        AlertGroup.Messages => Messages,
        AlertGroup.Requests => Requests,
        AlertGroup.Invitations => Invitations,
        AlertGroup.Answers => Answers,
        AlertGroup.Changes => Changes,
        AlertGroup.Reminders => Reminders,
        _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Unknown alert group.")
    };
}
