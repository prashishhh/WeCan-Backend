namespace WeCan.Application.Features.Events.Events;

/// <summary>A change of a published event that waits for staff, for its organizer.</summary>
/// <param name="Title">The new title.</param>
/// <param name="Description">The new description.</param>
/// <param name="Category">The code of the new category.</param>
/// <param name="AreaCode">The new city or municipality.</param>
/// <param name="Venue">The new venue, or null for one that is only online.</param>
/// <param name="PlaceId">The listed place it names, or null.</param>
/// <param name="OnlineLink">The new link, or null.</param>
/// <param name="SentAt">Since when it waits.</param>
public sealed record EventChange(string Title, string Description, string Category, string AreaCode, string? Venue,
    Guid? PlaceId, string? OnlineLink, DateTimeOffset SentAt);
