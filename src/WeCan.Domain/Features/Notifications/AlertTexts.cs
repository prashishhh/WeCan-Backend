namespace WeCan.Domain.Features.Notifications;

/// <summary>The words of an alert.</summary>
/// <param name="Title">The first line.</param>
/// <param name="Body">The second line.</param>
public sealed record AlertText(string Title, string Body);

/// <summary>What the phone shows for each kind of notification.</summary>
/// <remarks>
/// A locked phone can be read by anybody near it. No text names a person or a plan, or repeats what somebody wrote. The
/// app shows that after it is opened.
/// </remarks>
public static class AlertTexts
{
    /// <summary>The words for a kind that reaches the phone.</summary>
    /// <param name="kind">What happened.</param>
    /// <param name="language">The language of the phone.</param>
    public static AlertText For(NotificationKind kind, AlertLanguage language) => language switch
    {
        AlertLanguage.English => English(kind),
        AlertLanguage.Nepali => Nepali(kind),
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown language.")
    };

    /// <summary>The words of the one alert after quiet hours.</summary>
    /// <param name="language">The language of the phone.</param>
    public static AlertText Summary(AlertLanguage language) => language switch
    {
        AlertLanguage.English => new("New notifications", "Something new is waiting for you in WeCan."),
        AlertLanguage.Nepali => new("नयाँ सूचनाहरू", "WeCan मा तपाईंका लागि नयाँ सूचना आएको छ।"),
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unknown language.")
    };

    private static AlertText English(NotificationKind kind) => kind switch
    {
        NotificationKind.MessageReceived => new("New message", "Someone wrote to you."),
        NotificationKind.ConnectionRequested => new("New connection request", "Someone wants to connect with you."),
        NotificationKind.ActivityRequested => new("New join request", "Someone wants to join your activity."),
        NotificationKind.CommunityRequested => new("New join request", "Someone wants to join your community."),
        NotificationKind.ApplicationReceived => new("New application", "Someone applied to your opportunity."),
        NotificationKind.NowInvitationReceived => new("WE CAN NOW", "Someone wants to join you now."),
        NotificationKind.ActivityInvited => new("New invitation", "You are invited to an activity."),
        NotificationKind.CommunityInvited => new("New invitation", "You are invited to a community."),
        NotificationKind.ConnectionAccepted => new("Request accepted", "You have a new connection."),
        NotificationKind.ConnectionMatched => new("New connection", "You both want to connect."),
        NotificationKind.NowInvitationAccepted => new("Invitation accepted", "You can chat and meet now."),
        NotificationKind.ActivityAccepted => new("You are in", "Your request to join an activity was accepted."),
        NotificationKind.ActivityDeclined => new("Activity update", "You do not have a place in an activity."),
        NotificationKind.CommunityAccepted => new("You are in", "Your request to join a community was accepted."),
        NotificationKind.ApplicationAccepted => new("Application accepted", "You can chat with the publisher now."),
        NotificationKind.ApplicationDeclined => new("Application update", "Your application was not accepted."),
        NotificationKind.ActivityChanged => new("Activity changed", "Check the new time or place."),
        NotificationKind.ActivityCancelled => new("Activity cancelled", "An activity you joined will not take place."),
        NotificationKind.EventChanged => new("Event changed", "See what is new, such as the time or place."),
        NotificationKind.EventCancelled => new("Event cancelled", "An event you registered for will not take place."),
        NotificationKind.EventRegistrationRemoved => new("Event update", "You no longer have a seat at an event."),
        NotificationKind.NowPlanCancelled => new("WE CAN NOW", "Your plan to meet now was cancelled."),
        NotificationKind.ActivityReminder => new("Starting soon", "Your activity starts soon."),
        NotificationKind.EventReminder => new("Starting soon", "Your event starts soon."),
        _ => throw NoAlert(kind)
    };

    private static AlertText Nepali(NotificationKind kind) => kind switch
    {
        NotificationKind.MessageReceived => new("नयाँ सन्देश", "कसैले तपाईंलाई सन्देश पठाउनुभयो।"),
        NotificationKind.ConnectionRequested => new("नयाँ जडान अनुरोध", "कोही तपाईंसँग जोडिन चाहनुहुन्छ।"),
        NotificationKind.ActivityRequested => new("सहभागी हुने अनुरोध", "कोही तपाईंको गतिविधिमा सहभागी हुन चाहनुहुन्छ।"),
        NotificationKind.CommunityRequested => new("सहभागी हुने अनुरोध", "कोही तपाईंको समुदायमा सहभागी हुन चाहनुहुन्छ।"),
        NotificationKind.ApplicationReceived => new("नयाँ आवेदन", "कसैले तपाईंको अवसरमा आवेदन दिनुभयो।"),
        NotificationKind.NowInvitationReceived => new("WE CAN NOW", "कोही अहिले तपाईंसँग भेट्न चाहनुहुन्छ।"),
        NotificationKind.ActivityInvited => new("नयाँ निमन्त्रणा", "तपाईंलाई एउटा गतिविधिमा निमन्त्रणा आएको छ।"),
        NotificationKind.CommunityInvited => new("नयाँ निमन्त्रणा", "तपाईंलाई एउटा समुदायमा निमन्त्रणा आएको छ।"),
        NotificationKind.ConnectionAccepted => new("अनुरोध स्वीकृत", "तपाईंको नयाँ जडान बनेको छ।"),
        NotificationKind.ConnectionMatched => new("नयाँ जडान", "तपाईं दुवै जना जोडिन चाहनुहुन्छ।"),
        NotificationKind.NowInvitationAccepted => new("निमन्त्रणा स्वीकृत", "अब कुराकानी गरेर भेट्न सक्नुहुन्छ।"),
        NotificationKind.ActivityAccepted => new("तपाईं सहभागी हुनुभयो", "गतिविधिमा सहभागी हुने अनुरोध स्वीकृत भयो।"),
        NotificationKind.ActivityDeclined => new("गतिविधिको जानकारी", "एउटा गतिविधिमा तपाईंको स्थान छैन।"),
        NotificationKind.CommunityAccepted => new("तपाईं सहभागी हुनुभयो", "समुदायमा सहभागी हुने अनुरोध स्वीकृत भयो।"),
        NotificationKind.ApplicationAccepted => new("आवेदन स्वीकृत", "अब प्रकाशकसँग कुराकानी गर्न सक्नुहुन्छ।"),
        NotificationKind.ApplicationDeclined => new("आवेदनको जानकारी", "तपाईंको आवेदन स्वीकृत भएन।"),
        NotificationKind.ActivityChanged => new("गतिविधि परिवर्तन भयो", "नयाँ समय वा स्थान हेर्नुहोस्।"),
        NotificationKind.ActivityCancelled => new("गतिविधि रद्द भयो", "तपाईं सहभागी भएको एउटा गतिविधि हुने छैन।"),
        NotificationKind.EventChanged => new("कार्यक्रम परिवर्तन भयो", "समय वा स्थान जस्ता नयाँ विवरण हेर्नुहोस्।"),
        NotificationKind.EventCancelled => new("कार्यक्रम रद्द भयो", "तपाईंले दर्ता गरेको एउटा कार्यक्रम हुने छैन।"),
        NotificationKind.EventRegistrationRemoved => new("कार्यक्रमको जानकारी", "एउटा कार्यक्रममा तपाईंको सिट अब छैन।"),
        NotificationKind.NowPlanCancelled => new("WE CAN NOW", "अहिले भेट्ने तपाईंको योजना रद्द भयो।"),
        NotificationKind.ActivityReminder => new("चाँडै सुरु हुँदैछ", "तपाईंको गतिविधि चाँडै सुरु हुँदैछ।"),
        NotificationKind.EventReminder => new("चाँडै सुरु हुँदैछ", "तपाईंको कार्यक्रम चाँडै सुरु हुँदैछ।"),
        _ => throw NoAlert(kind)
    };

    private static ArgumentOutOfRangeException NoAlert(NotificationKind kind) =>
        new(nameof(kind), kind, "This kind stays in the app.");
}
