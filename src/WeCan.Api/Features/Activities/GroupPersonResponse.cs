using WeCan.Api.Features.Media;
using WeCan.Application.Features.Activities.Activities;

namespace WeCan.Api.Features.Activities;

/// <summary>A person who hosts a plan or takes part in a group.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Username">
/// Their username, or null while they do not appear in People. Their profile cannot be opened then.
/// </param>
/// <param name="Photo">Where to open their main photo, or null in the same case or while they have none.</param>
public sealed record GroupPersonResponse(Guid UserId, string DisplayName, string? Username, PhotoLinksResponse? Photo)
{
    /// <summary>Maps the application's person to the contract.</summary>
    internal static GroupPersonResponse From(GroupPerson person) => new(person.UserId, person.DisplayName,
        person.Username, person.Photo is { } photo ? PhotoLinksResponse.From(photo) : null);
}
