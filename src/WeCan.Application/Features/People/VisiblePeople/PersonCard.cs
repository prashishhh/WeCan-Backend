using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Application.Features.People.VisiblePeople;

/// <summary>A person as the list shows them.</summary>
/// <param name="UserId">The account.</param>
/// <param name="DisplayName">The name shown to others.</param>
/// <param name="Username">The unique name.</param>
/// <param name="Age">Their age in years, or null unless they show it.</param>
/// <param name="Area">The city or municipality they chose.</param>
/// <param name="Distance">How far that is from the caller's.</param>
/// <param name="Intents">Codes of what they look for.</param>
/// <param name="SharedInterests">Codes of the interests both have.</param>
/// <param name="Photo">Where to open their main photo.</param>
/// <param name="Contact">What is between them and the caller.</param>
public sealed record PersonCard(Guid UserId, string DisplayName, string Username, int? Age, AreaChoice Area,
    AreaDistance Distance, IReadOnlyList<string> Intents, IReadOnlyList<string> SharedInterests, PhotoLinks? Photo,
    PersonContact Contact);

/// <summary>How far apart two people's areas are.</summary>
/// <param name="IsSameArea">Whether both chose the same one.</param>
/// <param name="Kilometres">The rounded distance, or null in the same area.</param>
public sealed record AreaDistance(bool IsSameArea, int? Kilometres);

/// <summary>What is between the caller and another person.</summary>
/// <param name="State">
/// <c>none</c>, <c>request_sent</c>, <c>request_received</c> or <c>connected</c>, seen from the caller.
/// </param>
/// <param name="Id">The request or connection, or null for none.</param>
public sealed record PersonContact(string State, Guid? Id)
{
    /// <summary>The state while a request of the other person waits for the caller's answer.</summary>
    public const string RequestReceived = "request_received";
}

/// <summary>A person's whole profile, as others see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Bio">Their public text.</param>
/// <param name="Interests">Codes of all their interests.</param>
/// <param name="Languages">Codes of their languages.</param>
/// <param name="Photos">Their approved photos, the main one first.</param>
public sealed record PersonProfile(PersonCard Card, string Bio, IReadOnlyList<string> Interests,
    IReadOnlyList<string> Languages, IReadOnlyList<PersonPhoto> Photos);

/// <summary>One approved photo of a person.</summary>
/// <param name="Id">The photo, which a report can name.</param>
/// <param name="Links">Where to open it.</param>
public sealed record PersonPhoto(Guid Id, PhotoLinks Links);
