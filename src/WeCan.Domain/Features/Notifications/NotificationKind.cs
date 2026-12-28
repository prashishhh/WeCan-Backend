namespace WeCan.Domain.Features.Notifications;

/// <summary>
/// What a notification is about. Values match <c>notifications.kind</c> and are never renumbered. Each feature adds its
/// own.
/// </summary>
public enum NotificationKind
{
    /// <summary>Someone asks to connect. The subject is the request.</summary>
    ConnectionRequested = 1,

    /// <summary>Someone accepted the recipient's request. The subject is the connection.</summary>
    ConnectionAccepted = 2,

    /// <summary>Someone wrote in a chat. The subject is the chat, which has one notification until it is read.</summary>
    MessageReceived = 3,

    /// <summary>Staff finished the review of the recipient's report. The subject is the report.</summary>
    ReportReviewed = 4,

    /// <summary>Staff warned the recipient. The subject is the account notice.</summary>
    WarningReceived = 5,

    /// <summary>Staff removed something of the recipient. The subject is the account notice.</summary>
    ContentRemoved = 6,

    /// <summary>Staff approved a photo of the recipient. The subject is the photo.</summary>
    PhotoApproved = 7,

    /// <summary>Staff refused a photo of the recipient. The subject is the photo, which holds why.</summary>
    PhotoRefused = 8,

    /// <summary>Someone wants to join the recipient's WE CAN NOW session. The subject is the invitation.</summary>
    NowInvitationReceived = 9,

    /// <summary>Someone accepted the recipient's WE CAN NOW invitation. The subject is the invitation.</summary>
    NowInvitationAccepted = 10,

    /// <summary>The recipient's own WE CAN NOW session is about to end. The subject is the session.</summary>
    NowEnding = 11,

    /// <summary>People ask to join the recipient's activity. One notification stays until nobody waits.</summary>
    ActivityRequested = 12,

    /// <summary>The host accepted the recipient's request. The subject is the activity, as for the kinds below.</summary>
    ActivityAccepted = 13,

    /// <summary>The host refused the recipient's request, or removed them.</summary>
    ActivityDeclined = 14,

    /// <summary>The time or place of an activity the recipient takes part in changed.</summary>
    ActivityChanged = 15,

    /// <summary>An activity the recipient takes part in was cancelled.</summary>
    ActivityCancelled = 16,

    /// <summary>An activity the recipient hosts or takes part in is about to start.</summary>
    ActivityReminder = 17,

    /// <summary>A host invited the recipient.</summary>
    ActivityInvited = 18,

    /// <summary>Staff opened the recipient's community. The subject is the community, as for the kinds below.</summary>
    CommunityApproved = 19,

    /// <summary>Staff refused the recipient's community, which holds why.</summary>
    CommunityRefused = 20,

    /// <summary>People ask to join a community the recipient manages. One notification stays until nobody waits.</summary>
    CommunityRequested = 21,

    /// <summary>The recipient's request was accepted.</summary>
    CommunityAccepted = 22,

    /// <summary>Somebody invited the recipient to a community.</summary>
    CommunityInvited = 23,

    /// <summary>The recipient has another role, or became the owner.</summary>
    CommunityRoleChanged = 24,

    /// <summary>Somebody replied to a post of the recipient. The subject is the post.</summary>
    CommunityReplied = 25,

    /// <summary>Staff approved an event, and others can find it.</summary>
    EventApproved = 26,

    /// <summary>Staff refused an event. Its organizer reads why in the event.</summary>
    EventRefused = 27,

    /// <summary>An event was to start before staff decided, so it never went public.</summary>
    EventCheckExpired = 28,

    /// <summary>The recipient has a seat at an event.</summary>
    EventRegistered = 29,

    /// <summary>The organizer took the recipient's seat away.</summary>
    EventRegistrationRemoved = 30,

    /// <summary>The time, the venue or the link of an event changed.</summary>
    EventChanged = 31,

    /// <summary>The organizer wrote an update.</summary>
    EventUpdated = 32,

    /// <summary>An event was cancelled.</summary>
    EventCancelled = 33,

    /// <summary>An event is about to start.</summary>
    EventReminder = 34,

    /// <summary>Staff approved the cover of an event. The subject is the event.</summary>
    EventCoverApproved = 35,

    /// <summary>Staff refused the cover of an event. The one who added it reads why in the event.</summary>
    EventCoverRefused = 36,

    /// <summary>Staff approved the cover of a community. The subject is the community.</summary>
    CommunityCoverApproved = 37,

    /// <summary>Staff refused the cover of a community. Its owner and admins read why in the community.</summary>
    CommunityCoverRefused = 38,

    /// <summary>Staff took the place of a coming activity off the list. Only its host is told, and the plan stays.</summary>
    ActivityPlaceHidden = 39,

    /// <summary>Staff took the place of a coming event off the list. Only its organizer is told, and the plan stays.</summary>
    EventPlaceHidden = 40,

    /// <summary>Staff approved a listing, and others can find it.</summary>
    OpportunityApproved = 41,

    /// <summary>Staff refused a listing. Its publisher reads why in the listing.</summary>
    OpportunityRefused = 42,

    /// <summary>A listing was to close before staff decided about it.</summary>
    OpportunityCheckExpired = 43,

    /// <summary>A listing is about to close.</summary>
    OpportunityClosing = 44,

    /// <summary>Somebody applied to the publisher's listing. One notification stands for all who wait.</summary>
    ApplicationReceived = 45,

    /// <summary>The publisher accepted an application, and the private chat is open.</summary>
    ApplicationAccepted = 46,

    /// <summary>The publisher declined an application.</summary>
    ApplicationDeclined = 47,

    /// <summary>Staff refused a name of the person, who has to choose a new one.</summary>
    NewNameRequired = 48,

    /// <summary>Staff approved a change of a community. The subject is the community.</summary>
    CommunityChangeApproved = 49,

    /// <summary>Staff refused a change of a community. The approved version stays, and the reason is in the community.</summary>
    CommunityChangeRefused = 50,

    /// <summary>Staff approved a change of an event.</summary>
    EventChangeApproved = 51,

    /// <summary>Staff refused a change of an event. The approved version stays, and the reason is in the event.</summary>
    EventChangeRefused = 52,

    /// <summary>Staff approved a change of a listing.</summary>
    OpportunityChangeApproved = 53,

    /// <summary>Staff refused a change of a listing. The approved version stays, and the reason is in the listing.</summary>
    OpportunityChangeRefused = 54,

    /// <summary>An event started before staff decided about its change, which is dropped.</summary>
    EventChangeExpired = 55,

    /// <summary>A community of the recipient changed what it says about itself.</summary>
    CommunityChanged = 56,

    /// <summary>A listing that the recipient applied to changed.</summary>
    OpportunityChanged = 57,

    /// <summary>Two people chose each other, and their chat is open. It is told to the one who chose first.</summary>
    ConnectionMatched = 58,

    /// <summary>The other person ended an accepted WE CAN NOW plan. The subject is the invitation.</summary>
    NowPlanCancelled = 59
}
