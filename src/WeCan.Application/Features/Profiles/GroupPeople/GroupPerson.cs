using WeCan.Application.Features.Media.Storage;

namespace WeCan.Application.Features.Profiles.GroupPeople;

/// <summary>A person who hosts a plan or takes part in a group.</summary>
/// <param name="UserId">The account.</param>
/// <param name="DisplayName">The name shown to others.</param>
/// <param name="Username">Their username, or null while they do not appear in People for the viewer.</param>
/// <param name="Photo">Where to open their main photo, or null in the same case or while they have none.</param>
public sealed record GroupPerson(Guid UserId, string DisplayName, string? Username, PhotoLinks? Photo);
