using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Events.ListEventRegistrations;

/// <summary>One page of registered people.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record EventRegistrationListResponse(IReadOnlyList<EventRegistrationResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static EventRegistrationListResponse From(Page<EventRegistration> page) =>
        new([.. page.Items.Select(item => new EventRegistrationResponse(item.UserId, item.DisplayName,
            item.RegisteredAt))], page.Next?.Encode());
}

/// <summary>One registered person.</summary>
/// <param name="UserId">The account, for removing or reporting the person.</param>
/// <param name="DisplayName">The display name. Nothing else of the profile is shown.</param>
/// <param name="RegisteredAt">When they registered, in UTC.</param>
public sealed record EventRegistrationResponse(Guid UserId, string DisplayName, DateTimeOffset RegisteredAt);
