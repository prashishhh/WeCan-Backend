namespace WeCan.Domain.Features.Registration;

/// <summary>
/// Which consent documents registration collects and which decisions each one allows.
/// </summary>
/// <remarks>
/// Terms must be accepted and the privacy notice acknowledged before an account can exist. Marketing is a separate,
/// optional opt-in: a missing marketing decision means no opt-in. Nothing is ever recorded on the applicant's behalf.
/// </remarks>
public static class RegistrationConsents
{
    /// <summary>The terms of service. Registration requires acceptance.</summary>
    public const string Terms = "terms";

    /// <summary>The privacy notice. Registration requires acknowledgement.</summary>
    public const string Privacy = "privacy";

    /// <summary>Optional marketing messages. Accepting or declining is the applicant's choice.</summary>
    public const string Marketing = "marketing";

    /// <summary>Document types that registration collects, in display order.</summary>
    public static readonly IReadOnlyList<string> DocumentTypes = [Terms, Privacy, Marketing];

    /// <summary>Returns true when the action is a valid registration decision for the document type.</summary>
    public static bool IsAllowed(string documentType, ConsentAction action) => (documentType, action) switch
    {
        (Terms, ConsentAction.Accept) => true,
        (Privacy, ConsentAction.Acknowledge) => true,
        (Marketing, ConsentAction.Accept or ConsentAction.Decline) => true,
        _ => false
    };

    /// <summary>Returns true for the document types that every account must have decided.</summary>
    public static bool IsRequired(string documentType) => documentType is Terms or Privacy;

    /// <summary>Parses the wire name of an action. Withdrawal is not a registration decision.</summary>
    public static ConsentAction? ParseAction(string? value) => value switch
    {
        "accept" => ConsentAction.Accept,
        "acknowledge" => ConsentAction.Acknowledge,
        "decline" => ConsentAction.Decline,
        _ => null
    };

    /// <summary>Returns the wire name of an action.</summary>
    public static string Name(ConsentAction action) => action switch
    {
        ConsentAction.Accept => "accept",
        ConsentAction.Acknowledge => "acknowledge",
        ConsentAction.Decline => "decline",
        ConsentAction.Withdraw => "withdraw",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };
}
