using WeCan.Application.Features.Events.Events;

namespace WeCan.Api.Features.Events.GetEvent;

/// <summary>A change of a published event that waits for staff. An app fills its form with it.</summary>
/// <param name="Title">The new title.</param>
/// <param name="Description">The new description.</param>
/// <param name="Category">The code of the new category.</param>
/// <param name="AreaCode">The new city or municipality.</param>
/// <param name="Venue">The new venue, or null for one that is only online.</param>
/// <param name="PlaceId">The listed place it names, or null.</param>
/// <param name="OnlineLink">The new link, or null.</param>
/// <param name="SentAt">Since when it waits, in UTC.</param>
public sealed record EventChangeResponse(string Title, string Description, string Category, string AreaCode,
    string? Venue, Guid? PlaceId, string? OnlineLink, DateTimeOffset SentAt)
{
    /// <summary>Maps the application's change to the contract.</summary>
    internal static EventChangeResponse? From(EventChange? change) => change is null ? null : new(change.Title,
        change.Description, change.Category, change.AreaCode, change.Venue, change.PlaceId, change.OnlineLink,
        change.SentAt);
}
