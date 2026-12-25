using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.BannedWords;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.BannedWords;

/// <summary>The banned word list, edited on the moderation role. A removed word stays as an inactive row.</summary>
internal sealed class PostgresBannedWordEditor(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IBannedWordEditor
{
    public async Task<IReadOnlyList<ListedWord>> ListAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "SELECT word, language FROM wecan.banned_words WHERE is_active ORDER BY language, word");
        var words = new List<ListedWord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            words.Add(new ListedWord(reader.GetString(0), reader.GetString(1)));
        }

        return words;
    }

    public Task<bool> AddAsync(BannedWord word, StaffDecision decision, CancellationToken cancellationToken) =>
        ChangeAsync("""
            INSERT INTO wecan.banned_words AS b (word, language, is_active) VALUES (@word, @language, true)
            ON CONFLICT (word, language) DO UPDATE SET is_active = true WHERE NOT b.is_active
            """, StaffActionKind.BannedWordAdded, word, decision, cancellationToken);

    public Task<bool> RemoveAsync(BannedWord word, StaffDecision decision, CancellationToken cancellationToken) =>
        ChangeAsync("""
            UPDATE wecan.banned_words SET is_active = false
            WHERE word = @word AND language = @language AND is_active
            """, StaffActionKind.BannedWordRemoved, word, decision, cancellationToken);

    private async Task<bool> ChangeAsync(string sql, StaffActionKind kind, BannedWord word, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var command = new NpgsqlCommand(sql, connection, transaction))
        {
            command.Add("word", NpgsqlDbType.Text, word.Text);
            command.Add("language", NpgsqlDbType.Text, word.Language);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return false;
            }
        }

        await ModerationSql.RecordAsync(connection, transaction, kind, decision,
            new ModerationSql.Details(Word: word.Text), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
