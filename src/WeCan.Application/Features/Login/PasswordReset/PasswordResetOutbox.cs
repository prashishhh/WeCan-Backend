using System.Threading.Channels;

namespace WeCan.Application.Features.Login.PasswordReset;

/// <summary>
/// Holds reset codes in memory between the request that creates them and the background sender that delivers them.
/// </summary>
/// <remarks>
/// <para>
/// Delivery happens after the response, so a request for a contact with an account and one for a contact without an
/// account take the same time and return the same answer. Sending inline would make the first measurably slower.
/// </para>
/// <para>
/// The queue lives in memory and is bounded. A code still waiting when the server stops, or one refused because the
/// queue is full, is simply not sent; its request still counted toward the send limits, and the person asks again.
/// Nothing in the queue is ever written to disk or to a log.
/// </para>
/// </remarks>
public sealed class PasswordResetOutbox
{
    /// <summary>Codes that may wait at once. Far above the send limits of a single server.</summary>
    public const int Capacity = 1_000;

    private readonly Channel<PasswordResetCode> channel = Channel.CreateBounded<PasswordResetCode>(
        new BoundedChannelOptions(Capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false
        });

    /// <summary>Adds a code without waiting. Returns false when the queue is full and the code was not added.</summary>
    public bool TryEnqueue(PasswordResetCode code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return channel.Writer.TryWrite(code);
    }

    /// <summary>Returns codes as they arrive, until <paramref name="cancellationToken"/> is cancelled.</summary>
    public IAsyncEnumerable<PasswordResetCode> ReadAllAsync(CancellationToken cancellationToken) =>
        channel.Reader.ReadAllAsync(cancellationToken);
}
