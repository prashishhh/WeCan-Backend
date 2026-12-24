using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.Delivery;

/// <summary>
/// Runs a code send at most once per idempotency key. Without a key, the send simply runs.
/// </summary>
/// <remarks>
/// Only accepted sends are remembered. Any other outcome releases the key, so a retry runs the request again and
/// meets the same quota and validation rules.
/// </remarks>
public sealed class IdempotentSends(IRegistrationIdempotency store, IVerificationHasher hasher, TimeProvider clock)
{
    /// <summary>Runs <paramref name="send"/> unless the same key already produced a result.</summary>
    /// <param name="operation">The operation name. The same key on another operation is a separate key.</param>
    /// <param name="key">The client's key, already checked with <see cref="IdempotencyKey.IsWellFormed"/>.</param>
    /// <param name="request">The normalized request content that a retry must repeat exactly.</param>
    /// <param name="send">The send to run once.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    public async Task<SendCodeResult> RunAsync(string operation, string? key, string request,
        Func<CancellationToken, Task<SendCodeResult>> send, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(send);
        if (key is null)
        {
            return await send(cancellationToken);
        }

        var keyVerifier = hasher.IdempotencyKey(operation, key);
        var claim = await store.ClaimAsync(keyVerifier, hasher.RequestFingerprint(operation, request),
            clock.GetUtcNow(), cancellationToken);
        switch (claim)
        {
            case IdempotencyClaim.Completed completed:
                return Replay(completed.Send);
            case IdempotencyClaim.Running:
                return new SendCodeResult.InProgress();
            case IdempotencyClaim.Conflict:
                return new SendCodeResult.KeyReused();
        }

        SendCodeResult? result = null;
        try
        {
            result = await send(cancellationToken);
            if (result is SendCodeResult.Accepted accepted)
            {
                var now = clock.GetUtcNow();
                // The code was already handed to the provider, so the record must not be cancelled half way.
                await store.CompleteAsync(keyVerifier, new AcceptedSend(accepted.RegistrationId,
                    accepted.MaskedDestination, accepted.Channel, now + accepted.CodeExpiresIn,
                    now + accepted.ResendAvailableIn),
                    CancellationToken.None);
            }

            return result;
        }
        finally
        {
            if (result is not SendCodeResult.Accepted)
            {
                await store.ReleaseAsync(keyVerifier, CancellationToken.None);
            }
        }
    }

    private SendCodeResult.Accepted Replay(AcceptedSend send)
    {
        var now = clock.GetUtcNow();
        return new SendCodeResult.Accepted(send.RegistrationId, send.MaskedDestination, send.Channel,
            Remaining(send.CodeExpiresAt - now), Remaining(send.ResendAvailableAt - now));
    }

    private static TimeSpan Remaining(TimeSpan value) => value > TimeSpan.Zero ? value : TimeSpan.Zero;
}
