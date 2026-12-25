using System.Security.Cryptography;
using System.Text;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Staff;

/// <summary>
/// Encrypts the authenticator secrets of staff at rest with AES-256-GCM, so a copy of the database alone never yields a
/// working code.
/// </summary>
/// <remarks>
/// The key is derived with HKDF-SHA256 from Registration:VerificationKey under a label of its own. The stored value is a
/// version byte, a random 12-byte nonce, the ciphertext and the 16-byte tag. The staff account is bound as associated
/// data, so a secret copied to another account's row fails to decrypt. Replacing the verification key makes the secrets
/// unreadable, and every member of the team then needs a new invitation.
/// </remarks>
internal sealed class AuthenticatorSecretProtector
{
    private const byte Version = 1;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly byte[] Label = Encoding.ASCII.GetBytes("wecan:staff-authenticator:v1");

    private readonly byte[] key;

    public AuthenticatorSecretProtector(VerificationKey verificationKey)
    {
        ArgumentNullException.ThrowIfNull(verificationKey);
        key = HKDF.DeriveKey(HashAlgorithmName.SHA256, verificationKey.Value.Span.ToArray(), 32, salt: [], Label);
    }

    /// <summary>Encrypts the secret of one staff account.</summary>
    public byte[] Protect(Guid staffId, ReadOnlySpan<byte> secret)
    {
        var stored = new byte[1 + NonceBytes + secret.Length + TagBytes];
        stored[0] = Version;
        var nonce = stored.AsSpan(1, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, secret, stored.AsSpan(1 + NonceBytes, secret.Length),
            stored.AsSpan(1 + NonceBytes + secret.Length), staffId.ToByteArray());
        return stored;
    }

    /// <summary>Decrypts a stored value, or returns null when it was not made for this account with this key.</summary>
    public byte[]? Unprotect(Guid staffId, byte[] stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        if (stored.Length <= 1 + NonceBytes + TagBytes || stored[0] != Version)
        {
            return null;
        }

        var secret = new byte[stored.Length - 1 - NonceBytes - TagBytes];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(stored.AsSpan(1, NonceBytes), stored.AsSpan(1 + NonceBytes, secret.Length),
                stored.AsSpan(1 + NonceBytes + secret.Length), secret, staffId.ToByteArray());
            return secret;
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
    }
}
