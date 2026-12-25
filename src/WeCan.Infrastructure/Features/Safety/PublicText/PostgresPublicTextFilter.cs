using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Domain.Features.Safety;

namespace WeCan.Infrastructure.Features.Safety.PublicText;

/// <summary>The banned word list from the database, kept in memory for a minute.</summary>
/// <remarks>
/// A change by staff therefore reaches every server within a minute. When the list cannot be read and the kept one is
/// too old, the check fails and nothing is saved, so an outage never lets a text through unchecked.
/// </remarks>
internal sealed class PostgresPublicTextFilter(
    [FromKeyedServices(DependencyInjection.SafetyDatabase)] NpgsqlDataSource dataSource, TimeProvider clock)
    : IPublicTextFilter
{
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(1);
    private volatile Loaded? loaded;

    private sealed record Loaded(BannedWordList Words, long At);

    public async Task<bool> AllowsAsync(string text, CancellationToken cancellationToken)
    {
        var current = loaded;
        if (current is null || clock.GetElapsedTime(current.At) >= KeptFor)
        {
            // Two requests may read the list at once. Both read the same list, so the later one changes nothing.
            var at = clock.GetTimestamp();
            loaded = current = new Loaded(await ReadAsync(cancellationToken), at);
        }

        return current.Words.Allows(text);
    }

    private async Task<BannedWordList> ReadAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT word FROM wecan.banned_words WHERE is_active");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var words = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            words.Add(reader.GetString(0));
        }

        return new BannedWordList(words);
    }
}
