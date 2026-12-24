using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Media.Images;
using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Infrastructure.Features.Media.Storage;

/// <summary>Photos in a private Cloudflare R2 bucket, reached through its S3 interface (decisions C34 and 0007).</summary>
/// <remarks>
/// The bucket has no public address. Phones open a photo with an address that is signed here and works for an hour, so
/// the pictures travel from Cloudflare and not through the API.
/// </remarks>
internal sealed partial class R2PhotoStorage(IAmazonS3 client, R2Options options, TimeProvider clock,
    ILogger<R2PhotoStorage> logger) : IPhotoStorage
{
    public bool IsAvailable => true;

    /// <summary>The client settings that R2 needs: no region, and none of the checksums that only Amazon offers.</summary>
    public static AmazonS3Config Configuration(R2Options options) => new()
    {
        ServiceURL = options.Endpoint,
        AuthenticationRegion = "auto",
        ForcePathStyle = true,
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        Timeout = TimeSpan.FromSeconds(15),
        MaxErrorRetry = 2
    };

    public async Task<bool> SaveAsync(string storageKey, ProcessedPhoto photo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photo);
        return await SaveAsync(storageKey, PhotoSize.Small, photo.Small, cancellationToken)
            && await SaveAsync(storageKey, PhotoSize.Large, photo.Large, cancellationToken);
    }

    public async Task<bool> DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        // One request per file: R2 takes a list only with a checksum that not every version of the client sends.
        foreach (var size in Enum.GetValues<PhotoSize>())
        {
            if (!await TryAsync("delete", token => client.DeleteObjectAsync(options.Bucket, Name(storageKey, size),
                token), cancellationToken))
            {
                return false;
            }
        }

        return true;
    }

    public PhotoLinks Links(string storageKey)
    {
        var expiresAt = clock.GetUtcNow() + PhotoRules.LinkLifetime;
        return new PhotoLinks(Link(PhotoSize.Small), Link(PhotoSize.Large), expiresAt);

        Uri Link(PhotoSize size) => new(client.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = options.Bucket,
            Key = Name(storageKey, size),
            Verb = HttpVerb.GET,
            Protocol = Protocol.HTTPS,
            Expires = DateTime.UtcNow + PhotoRules.LinkLifetime
        }));
    }

    private static string Name(string storageKey, PhotoSize size) => $"{storageKey}/{PhotoRules.Code(size)}.jpg";

    private async Task<bool> SaveAsync(string storageKey, PhotoSize size, ReadOnlyMemory<byte> content,
        CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content.ToArray(), writable: false);
        var request = new PutObjectRequest
        {
            BucketName = options.Bucket,
            Key = Name(storageKey, size),
            InputStream = stream,
            AutoCloseStream = false,
            ContentType = "image/jpeg",
            // R2 does not support signing the content in chunks. The request itself is signed and goes over TLS.
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true
        };
        // A photo never changes under its key. Only the phone that opened it may keep a copy.
        request.Headers.CacheControl = "private, max-age=86400";
        return await TryAsync("save", token => client.PutObjectAsync(request, token), cancellationToken);
    }

    private async Task<bool> TryAsync<T>(string action, Func<CancellationToken, Task<T>> call,
        CancellationToken cancellationToken)
        where T : AmazonWebServiceResponse
    {
        try
        {
            return (int)(await call(cancellationToken)).HttpStatusCode is >= 200 and < 300;
        }
        catch (AmazonS3Exception exception)
        {
            LogRefused(logger, action, exception.StatusCode, exception.ErrorCode);
            return false;
        }
        catch (Exception exception) when (exception is AmazonClientException or HttpRequestException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogUnreachable(logger, action, exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(LogLevel.Error, "The photo storage refused to {Action} a file: {Status} {Code}.")]
    private static partial void LogRefused(ILogger logger, string action, HttpStatusCode status, string? code);

    [LoggerMessage(LogLevel.Error, "The photo storage could not be reached to {Action} a file: {Failure}.")]
    private static partial void LogUnreachable(ILogger logger, string action, string failure);
}
