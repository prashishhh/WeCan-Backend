using WeCan.Application.Features.Moderation.ReportCases;

namespace WeCan.Api.Features.Moderation;

/// <summary>A person as staff see them. It never holds a contact or a birth date.</summary>
/// <param name="UserId">Their user identifier.</param>
/// <param name="Username">Their username, or null once the account is deleted.</param>
/// <param name="DisplayName">Their display name, or null once the account is deleted.</param>
/// <param name="Status">active, suspended, deactivated, pending_deletion, deleted or banned.</param>
public sealed record ReviewedPersonResponse(Guid UserId, string? Username, string? DisplayName, string Status)
{
    /// <summary>Maps the application's person to the contract.</summary>
    internal static ReviewedPersonResponse From(ReviewedPerson person) =>
        new(person.Id, person.Username, person.DisplayName, person.StatusCode);
}
