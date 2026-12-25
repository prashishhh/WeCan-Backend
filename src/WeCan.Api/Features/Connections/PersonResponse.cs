using WeCan.Api.Features.Media;
using WeCan.Application.Features.Connections.Connections;

namespace WeCan.Api.Features.Connections;

/// <summary>The other person of a request or connection.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="Photo">Where to open their main photo, or null while they have none.</param>
public sealed record PersonResponse(Guid UserId, string DisplayName, string Username, PhotoLinksResponse? Photo)
{
    /// <summary>Maps the application's name to the contract.</summary>
    internal static PersonResponse From(PersonName person) => new(person.UserId, person.DisplayName, person.Username,
        person.Photo is { } photo ? PhotoLinksResponse.From(photo) : null);
}
