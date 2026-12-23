using System.Security.Cryptography;
using System.Text;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Login.ExternalSignIn;

/// <summary>
/// Encrypts Apple refresh tokens at rest with AES-256-GCM, so a copy of the database alone never yields a token that
/// works at Apple.
/// </summary>
/// <remarks>
/// The key is derived with HKDF-SHA256 from Registration:VerificationKey under a label of its own, so it is never the
/// key of any other use and needs no setting of its own. The stored value is a version byte, a random 12-byte nonce,
/// the ciphertext and the 16-byte tag. Apple's subject is bound as associated data, so a token copied to another
/// Apple ID's row fails to decrypt. Replacing the verification key makes stored tokens unreadable; deletion then falls
/// back to the manual revocation Apple describes.
/// </remarks>
internal sealed class AppleTokenProtector
{
    private const byte Version = 1;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly byte[] Label = Encoding.ASCII.GetBytes("wecan:apple-refresh-token:v1");

    private readonly byte[] key;

    public AppleTokenProtector(VerificationKey verificationKey)
    {
        ArgumentNullException.ThrowIfNull(verificationKey);
        key = HKDF.DeriveKey(HashAlgorithmName.SHA256, verificationKey.Value.Span.ToArray(), 32, salt: [], Label);
    }

    /// <summary>Encrypts <paramref name="token"/> for the Apple ID <paramref name="subject"/>.</summary>
    public byte[] Protect(string subject, string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentException.ThrowIfNullOrEmpty(token);
        var plain = Encoding.UTF8.GetBytes(token);
        var sealedValue = new byte[1 + NonceBytes + plain.Length + TagBytes];
        sealedValue[0] = Version;
        var nonce = sealedValue.AsSpan(1, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, sealedValue.AsSpan(1 + NonceBytes, plain.Length),
            sealedValue.AsSpan(1 + NonceBytes + plain.Length), Encoding.UTF8.GetBytes(subject));
        CryptographicOperations.ZeroMemory(plain);
        return sealedValue;
    }

    /// <summary>Decrypts a stored value, or returns null when it was not made for this subject with this key.</summary>
    public string? Unprotect(string subject, byte[] sealedValue)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        ArgumentNullException.ThrowIfNull(sealedValue);
        if (sealedValue.Length <= 1 + NonceBytes + TagBytes || sealedValue[0] != Version)
        {
            return null;
        }

        var length = sealedValue.Length - 1 - NonceBytes - TagBytes;
        var plain = new byte[length];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(sealedValue.AsSpan(1, NonceBytes), sealedValue.AsSpan(1 + NonceBytes, length),
                sealedValue.AsSpan(1 + NonceBytes + length), plain, Encoding.UTF8.GetBytes(subject));
            return Encoding.UTF8.GetString(plain);
        }
        catch (AuthenticationTagMismatchException)
        {
            return null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }
}
