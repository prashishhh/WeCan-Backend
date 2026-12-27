namespace WeCan.Domain.Features.Notifications;

/// <summary>Codes and times of notifications.</summary>
public static class NotificationRules
{
    /// <summary>The unread count stops here. The app shows "99+".</summary>
    public const int UnreadShown = 100;

    /// <summary>How long a notification stays in the list.</summary>
    public static readonly TimeSpan KeptFor = TimeSpan.FromDays(90);

    /// <summary>The stable code of a kind.</summary>
    public static string Code(NotificationKind kind) => kind switch
    {
        NotificationKind.ConnectionRequested => "connection_requested",
        NotificationKind.ConnectionAccepted => "connection_accepted",
        NotificationKind.ConnectionMatched => "connection_matched",
        NotificationKind.MessageReceived => "message_received",
        NotificationKind.ReportReviewed => "report_reviewed",
        NotificationKind.WarningReceived => "warning_received",
        NotificationKind.ContentRemoved => "content_removed",
        NotificationKind.NewNameRequired => "new_name_required",
        NotificationKind.PhotoApproved => "photo_approved",
        NotificationKind.PhotoRefused => "photo_refused",
        NotificationKind.NowInvitationReceived => "now_invitation_received",
        NotificationKind.NowInvitationAccepted => "now_invitation_accepted",
        NotificationKind.NowEnding => "now_ending",
        NotificationKind.ActivityRequested => "activity_requested",
        NotificationKind.ActivityAccepted => "activity_accepted",
        NotificationKind.ActivityDeclined => "activity_declined",
        NotificationKind.ActivityChanged => "activity_changed",
        NotificationKind.ActivityCancelled => "activity_cancelled",
        NotificationKind.ActivityReminder => "activity_reminder",
        NotificationKind.ActivityInvited => "activity_invited",
        NotificationKind.CommunityApproved => "community_approved",
        NotificationKind.CommunityRefused => "community_refused",
        NotificationKind.CommunityRequested => "community_requested",
        NotificationKind.CommunityAccepted => "community_accepted",
        NotificationKind.CommunityInvited => "community_invited",
        NotificationKind.CommunityRoleChanged => "community_role_changed",
        NotificationKind.CommunityReplied => "community_replied",
        NotificationKind.EventApproved => "event_approved",
        NotificationKind.EventRefused => "event_refused",
        NotificationKind.EventCheckExpired => "event_check_expired",
        NotificationKind.EventRegistered => "event_registered",
        NotificationKind.EventRegistrationRemoved => "event_registration_removed",
        NotificationKind.EventChanged => "event_changed",
        NotificationKind.EventUpdated => "event_updated",
        NotificationKind.EventCancelled => "event_cancelled",
        NotificationKind.EventReminder => "event_reminder",
        NotificationKind.EventCoverApproved => "event_cover_approved",
        NotificationKind.EventCoverRefused => "event_cover_refused",
        NotificationKind.CommunityCoverApproved => "community_cover_approved",
        NotificationKind.CommunityCoverRefused => "community_cover_refused",
        NotificationKind.ActivityPlaceHidden => "activity_place_hidden",
        NotificationKind.EventPlaceHidden => "event_place_hidden",
        NotificationKind.OpportunityApproved => "opportunity_approved",
        NotificationKind.OpportunityRefused => "opportunity_refused",
        NotificationKind.OpportunityCheckExpired => "opportunity_check_expired",
        NotificationKind.OpportunityClosing => "opportunity_closing",
        NotificationKind.ApplicationReceived => "application_received",
        NotificationKind.ApplicationAccepted => "application_accepted",
        NotificationKind.ApplicationDeclined => "application_declined",
        NotificationKind.CommunityChangeApproved => "community_change_approved",
        NotificationKind.CommunityChangeRefused => "community_change_refused",
        NotificationKind.EventChangeApproved => "event_change_approved",
        NotificationKind.EventChangeRefused => "event_change_refused",
        NotificationKind.OpportunityChangeApproved => "opportunity_change_approved",
        NotificationKind.OpportunityChangeRefused => "opportunity_change_refused",
        NotificationKind.EventChangeExpired => "event_change_expired",
        NotificationKind.CommunityChanged => "community_changed",
        NotificationKind.OpportunityChanged => "opportunity_changed",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown notification kind.")
    };
}
