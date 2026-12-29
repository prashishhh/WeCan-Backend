using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Live;

namespace WeCan.Infrastructure.Features.Live;

/// <summary>Receives the notifications that <c>wecan.signal_live</c> and <c>wecan.signal_typing</c> send when a transaction commits.</summary>
/// <remarks>PostgreSQL already connects every API server, so no other service is needed (decision 0005).</remarks>
internal sealed class PostgresLiveSignals(
    [FromKeyedServices(DependencyInjection.ChatDatabase)] NpgsqlDataSource dataSource) : ILiveSignals
{
    /// <summary>How long the connection may be silent before it is tried, so a lost one is noticed.</summary>
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(30);

    public async Task ListenAsync(Action onListening, Action<LiveSignal> onSignal,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onListening);
        ArgumentNullException.ThrowIfNull(onSignal);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var received = new Queue<string>();
        connection.Notification += (_, notification) => received.Enqueue(notification.Payload);
        await RunAsync(connection, "LISTEN wecan_live", cancellationToken);
        onListening();
        while (true)
        {
            // Notifications arrive while this waits or runs a command, never at another time.
            while (received.TryDequeue(out var payload))
            {
                onSignal(Read(payload));
            }

            if (!await connection.WaitAsync(Silence, cancellationToken))
            {
                await RunAsync(connection, "SELECT 1", cancellationToken);
            }
        }
    }

    private static async Task RunAsync(NpgsqlConnection connection, string statement,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Only the two constant statements above are run.
        command.CommandText = statement;
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static LiveSignal Read(string payload)
    {
        using var document = JsonDocument.Parse(payload);
        var signal = document.RootElement;
        var subject = signal.GetProperty("subject");
        return new LiveSignal(signal.GetProperty("kind").GetString()!,
            subject.ValueKind is JsonValueKind.Null ? null : subject.GetGuid(),
            [.. signal.GetProperty("people").EnumerateArray().Select(person => person.GetGuid())],
            signal.TryGetProperty("person", out var typing)
                ? new TypingPerson(typing.GetGuid(), signal.GetProperty("name").GetString()!)
                : null);
    }
}
