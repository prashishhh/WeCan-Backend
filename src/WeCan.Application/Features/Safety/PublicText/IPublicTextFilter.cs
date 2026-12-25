namespace WeCan.Application.Features.Safety.PublicText;

/// <summary>
/// Checks a text that others will see before it is saved (decision C23): bios, plans, posts, listings, and notes sent
/// with a request. Chats are never checked. The text is not stored or logged.
/// </summary>
public interface IPublicTextFilter
{
    /// <summary>Whether the text holds none of the banned words. A failure to read the list refuses the save.</summary>
    Task<bool> AllowsAsync(string text, CancellationToken cancellationToken);
}
