using WeCan.Api.Features.Media;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.People.VisiblePeople;

namespace WeCan.Api.Features.People.GetPerson;

/// <summary>A person's whole profile, as others see it.</summary>
/// <param name="Person">What the list shows of them too.</param>
/// <param name="Bio">Their public text.</param>
/// <param name="Interests">Codes of all their interests.</param>
/// <param name="Languages">Codes of their languages.</param>
/// <param name="Photos">Their photos, the main one first.</param>
/// <param name="Request">
/// Their connection request while <c>person.contact.state</c> is <c>request_received</c>. Null in every other state.
/// </param>
public sealed record PersonProfileResponse(PersonCardResponse Person, string Bio, IReadOnlyList<string> Interests,
    IReadOnlyList<string> Languages, IReadOnlyList<PersonPhotoResponse> Photos,
    ReceivedRequestResponse? Request)
{
    /// <summary>Maps the application's profile to the contract.</summary>
    internal static PersonProfileResponse From(PersonProfile profile, ReceivedRequest? request) => new(
        PersonCardResponse.From(profile.Card),
        profile.Bio, profile.Interests, profile.Languages,
        [.. profile.Photos.Select(photo =>
            new PersonPhotoResponse(photo.Id, PhotoLinksResponse.From(photo.Links)))],
        request is null ? null : new ReceivedRequestResponse(request.Introduction, request.ExpiresAt));
}

/// <summary>A request the caller received. <c>person.contact.id</c> is the one to accept or decline.</summary>
/// <param name="Introduction">The sender's words, or null when they wrote none.</param>
/// <param name="ExpiresAt">When it stops waiting.</param>
public sealed record ReceivedRequestResponse(string? Introduction, DateTimeOffset ExpiresAt);

/// <summary>One photo of a person.</summary>
/// <param name="Id">The photo, which a report names as its target.</param>
/// <param name="Links">Where to open it.</param>
public sealed record PersonPhotoResponse(Guid Id, PhotoLinksResponse Links);
