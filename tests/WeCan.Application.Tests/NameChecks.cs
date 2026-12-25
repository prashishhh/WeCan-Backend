using WeCan.Application.Features.Safety.PublicText;

namespace WeCan.Application.Tests;

/// <summary>The check of names with a harmless stand-in for the banned words.</summary>
internal static class NameChecks
{
    public static PublicNameCheck Create() => new(new Filter());

    private sealed class Filter : IPublicTextFilter
    {
        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) =>
            Task.FromResult(!text.Split(' ', '.', '\n').Contains("turnip", StringComparer.OrdinalIgnoreCase));
    }
}
