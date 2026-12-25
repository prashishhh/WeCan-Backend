using System.Text.RegularExpressions;

namespace WeCan.Infrastructure.Features.Media.Storage;

/// <summary>The bucket at Cloudflare R2 and the token that opens it.</summary>
/// <param name="AccountId">The Cloudflare account, 32 hexadecimal digits.</param>
/// <param name="Bucket">The private bucket.</param>
/// <param name="AccessKeyId">The key of an API token that can read and write objects of this bucket only.</param>
/// <param name="SecretAccessKey">Its secret, from the environment only.</param>
internal sealed partial record R2Options(string AccountId, string Bucket, string AccessKeyId, string SecretAccessKey)
{
    /// <summary>The address of the account's storage.</summary>
    public string Endpoint => $"https://{AccountId}.r2.cloudflarestorage.com";

    /// <summary>Null when nothing is set. Throws when only a part is set or a value cannot be right.</summary>
    public static R2Options? Create(string? accountId, string? bucket, string? accessKeyId, string? secretAccessKey)
    {
        string?[] all = [accountId, bucket, accessKeyId, secretAccessKey];
        if (Array.TrueForAll(all, string.IsNullOrWhiteSpace))
        {
            return null;
        }

        if (Array.Exists(all, string.IsNullOrWhiteSpace) || !AccountPattern().IsMatch(accountId!)
            || !BucketPattern().IsMatch(bucket!))
        {
            throw new InvalidOperationException(
                "Configure R2:AccountId, R2:Bucket, R2:AccessKeyId and R2:SecretAccessKey together, or none of them.");
        }

        return new R2Options(accountId!, bucket!, accessKeyId!, secretAccessKey!);
    }

    /// <summary>Leaves the secret out, so it never reaches a log.</summary>
    public override string ToString() => $"R2 bucket {Bucket}";

    [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex AccountPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex BucketPattern();
}
