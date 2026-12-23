namespace WeCan.Infrastructure.Features.Registration.StartRegistration;

/// <summary>Secret for keyed verifiers. Loaded from a managed secret store, never from source control.</summary>
internal sealed class VerificationKey
{
    public const int MinimumBytes = 32;

    public VerificationKey(string? base64)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64 ?? string.Empty);
        }
        catch (FormatException)
        {
            bytes = [];
        }

        if (bytes.Length < MinimumBytes)
        {
            throw new InvalidOperationException(
                $"Configure Registration:VerificationKey as at least {MinimumBytes} random bytes in base64.");
        }

        Value = bytes;
    }

    public ReadOnlyMemory<byte> Value { get; }
}
