using WeCan.Api.Features.Media;
using WeCan.Application.Features.People.VisiblePeople;

namespace WeCan.Api.Features.People.GetPerson;

/// <summary>A person's whole profile, as others see it.</summary>
/// <param name="Person">What the list shows of them too.</param>
/// <param name="Bio">Their public text.</param>
/// <param name="Interests">Codes of all their interests.</param>
/// <param name="Languages">Codes of their languages.</param>
/// <param name="Photos">Their photos, the main one first.</param>
public sealed record PersonProfileResponse(PersonCardResponse Person, string Bio, IReadOnlyList<string> Interests,
    IReadOnlyList<string> Languages, IReadOnlyList<PersonPhotoResponse> Photos)
{
    /// <summary>Maps the application's profile to the contract.</summary>
    internal static PersonProfileResponse From(PersonProfile profile) => new(PersonCardResponse.From(profile.Card),
        profile.Bio, profile.Interests, profile.Languages,
        [.. profile.Photos.Select(photo =>
            new PersonPhotoResponse(photo.Id, PhotoLinksResponse.From(photo.Links)))]);
}

/// <summary>One photo of a person.</summary>
/// <param name="Id">The photo, which a report names as its target.</param>
/// <param name="Links">Where to open it.</param>
public sealed record PersonPhotoResponse(Guid Id, PhotoLinksResponse Links);
