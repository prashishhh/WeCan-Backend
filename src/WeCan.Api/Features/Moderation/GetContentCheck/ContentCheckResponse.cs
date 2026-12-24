using WeCan.Application.Features.Moderation.ContentChecks;

namespace WeCan.Api.Features.Moderation.GetContentCheck;

/// <summary>Content to check before others see it.</summary>
/// <param name="CheckId">The check.</param>
/// <param name="TargetType">What it is: community, event or opportunity.</param>
/// <param name="TargetId">The record.</param>
/// <param name="Owner">Whose it is.</param>
/// <param name="Content">What they sent. It does not change while it waits.</param>
/// <param name="SentAt">Since when it waits, in UTC.</param>
/// <param name="RefusedBefore">How often the same record was refused before.</param>
public sealed record ContentCheckResponse(Guid CheckId, string TargetType, Guid TargetId, ReviewedPersonResponse Owner,
    CheckedContentResponse Content, DateTimeOffset SentAt, int RefusedBefore)
{
    /// <summary>Maps the application's check to the contract.</summary>
    internal static ContentCheckResponse From(ContentCheck check) => new(check.Id, check.TargetCode, check.TargetId,
        ReviewedPersonResponse.From(check.Owner), new CheckedContentResponse(check.Content.Title,
            check.Content.Description, check.Content.Rules, check.Content.Category, check.Content.Scope,
            check.Content.Area, check.Content.Visibility, check.Content.Joining,
            check.Content.StartsAt, check.Content.EndsAt, check.Content.TimeZone, check.Content.Venue,
            check.Content.OnlineLink, check.Content.Capacity, check.Content.WorkArrangement, check.Content.Skills,
            check.Content.ClosesAt), check.SentAt, check.Refused);
}

/// <summary>The copied content. Which fields are set depends on what it is.</summary>
/// <param name="Title">Its name or title.</param>
/// <param name="Description">Its description.</param>
/// <param name="Rules">The rules of a community.</param>
/// <param name="Category">The English name of its category.</param>
/// <param name="Scope">Whom a community is for: local, regional or global.</param>
/// <param name="Area">The English name of its city or municipality with the district, or empty.</param>
/// <param name="Visibility">Who finds it: public, private, invite_only or community.</param>
/// <param name="Joining">How people join: open or approval.</param>
/// <param name="StartsAt">The start of an event, in UTC.</param>
/// <param name="EndsAt">Its end, in UTC.</param>
/// <param name="TimeZone">The time zone to show both in.</param>
/// <param name="Venue">Where an event takes place.</param>
/// <param name="OnlineLink">The address of an online event, to show as text and not as a link.</param>
/// <param name="Capacity">How many people can register for an event.</param>
/// <param name="WorkArrangement">Where the people of an opportunity work together: in_person, remote or both.</param>
/// <param name="Skills">The English names of the skills that an opportunity looks for.</param>
/// <param name="ClosesAt">
/// When an opportunity closes, in UTC. Null without a deadline: it then closes 60 days after its first publication.
/// </param>
public sealed record CheckedContentResponse(string Title, string Description, string? Rules, string? Category,
    string? Scope, string? Area, string? Visibility, string? Joining, DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt, string? TimeZone, string? Venue, string? OnlineLink, int? Capacity,
    string? WorkArrangement, IReadOnlyList<string>? Skills, DateTimeOffset? ClosesAt);
