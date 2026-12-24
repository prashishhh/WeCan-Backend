using WeCan.Application.Features.Discovery.SavedItems;

namespace WeCan.Application.Features.Discovery.ListSavedItems;

/// <summary>A saved item as its holder sees it now.</summary>
/// <param name="Type">The code of its type.</param>
/// <param name="ItemId">Its identifier.</param>
/// <param name="SavedAt">When it was saved.</param>
/// <param name="Card">What it shows, or null when it is no longer available. The reason is never given.</param>
public sealed record SavedItemView(string Type, Guid ItemId, DateTimeOffset SavedAt, ItemCard? Card);
