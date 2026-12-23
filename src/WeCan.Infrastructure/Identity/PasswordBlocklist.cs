using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace WeCan.Infrastructure.Identity;

// Offline membership check only. Identity remains responsible for password hashing.
internal sealed class PasswordBlocklist : IPasswordValidator<Account>
{
    private readonly FrozenSet<string> entries;

    public PasswordBlocklist(string? path)
    {
        entries = string.IsNullOrWhiteSpace(path)
            ? FrozenSet<string>.Empty
            : File.ReadLines(path).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        if (entries.Any(entry => entry.Length != 64 || !entry.All(char.IsAsciiHexDigit)))
        {
            throw new InvalidDataException("Expected one SHA-256 digest per blocklist line.");
        }
    }

    public Task<IdentityResult> ValidateAsync(UserManager<Account> manager, Account user, string? password)
    {
        if (entries.Count == 0)
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "PasswordScreeningUnavailable" }));
        }

        // Other validators handle malformed and oversized inputs.
        if (password is null or { Length: > 256 })
        {
            return Task.FromResult(IdentityResult.Success);
        }

        Span<byte> buffer = stackalloc byte[Encoding.UTF8.GetMaxByteCount(password.Length)];
        try
        {
            var length = Encoding.UTF8.GetBytes(password, buffer);
            var digest = Convert.ToHexString(SHA256.HashData(buffer[..length]));
            return Task.FromResult(entries.Contains(digest)
                ? IdentityResult.Failed(new IdentityError { Code = "PasswordBlocked", Description = "Choose another password." })
                : IdentityResult.Success);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
