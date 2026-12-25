using System.Collections.Concurrent;
using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Media.Images;
using WeCan.Infrastructure.Features.Media.Storage;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>The requests that reach Cloudflare R2, answered by a stand-in.</summary>
public sealed class R2PhotoStorageTests
{
    private const string Secret = "synthetic-secret-access-key";
    private static readonly string Account = new('0', 32);
    private static readonly string Key = new('b', 32);
    private static readonly ProcessedPhoto Photo = new("small"u8.ToArray(), "large"u8.ToArray());

    private sealed class Cloudflare(Func<HttpResponseMessage> respond) : HttpClientFactory
    {
        public ConcurrentQueue<(string Method, Uri Address, string Body, string? Cache, string? Hash)> Received { get; } = new();

        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(new Handler(this, respond));

        private sealed class Handler(Cloudflare owner, Func<HttpResponseMessage> respond) : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                owner.Received.Enqueue((request.Method.Method, request.RequestUri!,
                    request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken),
                    request.Headers.CacheControl?.ToString(),
                    request.Headers.TryGetValues("x-amz-content-sha256", out var hash) ? hash.Single() : null));
                return respond();
            }
        }
    }

    private sealed class Logs : ILogger<R2PhotoStorage>
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Enqueue(formatter(state, exception) + exception);
    }

    private static (R2PhotoStorage Storage, Cloudflare Cloudflare, Logs Logs, AmazonS3Client Client) Create(
        Func<HttpResponseMessage>? respond = null)
    {
        var options = R2Options.Create(Account, "wecan-photos", "access-key", Secret)!;
        var cloudflare = new Cloudflare(respond ?? (() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([])
        }));
        var configuration = R2PhotoStorage.Configuration(options);
        configuration.HttpClientFactory = cloudflare;
        configuration.MaxErrorRetry = 0;
        var client = new AmazonS3Client(new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey),
            configuration);
        var logs = new Logs();
        return (new R2PhotoStorage(client, options, TimeProvider.System, logs), cloudflare, logs, client);
    }

    [Fact]
    public async Task BothSizesAreSavedAndDeletedAsync()
    {
        var (storage, cloudflare, logs, client) = Create();
        using (client)
        {
            Assert.True(await storage.SaveAsync(Key, Photo, CancellationToken.None));
            Assert.True(await storage.DeleteAsync(Key, CancellationToken.None));
        }

        var root = $"https://{Account}.r2.cloudflarestorage.com/wecan-photos/{Key}";
        Assert.Equal([$"PUT {root}/small.jpg", $"PUT {root}/large.jpg", $"DELETE {root}/small.jpg",
            $"DELETE {root}/large.jpg"], cloudflare.Received.Select(sent =>
            $"{sent.Method} {sent.Address.GetLeftPart(UriPartial.Path)}"));
        var saved = cloudflare.Received.First();
        // The plain content: R2 refuses the chunks and trailing checksums that Amazon accepts.
        Assert.Equal("small", saved.Body);
        Assert.Equal("UNSIGNED-PAYLOAD", saved.Hash);
        Assert.Contains("private", saved.Cache, StringComparison.Ordinal);
        Assert.Empty(logs.Lines);
    }

    [Fact]
    public void AddressesAreSignedAndEnd()
    {
        var (storage, _, _, client) = Create();
        using (client)
        {
            var links = storage.Links(Key);
            Assert.Equal(Uri.UriSchemeHttps, links.Large.Scheme);
            Assert.EndsWith($"/wecan-photos/{Key}/large.jpg", links.Large.AbsolutePath, StringComparison.Ordinal);
            Assert.EndsWith($"/wecan-photos/{Key}/small.jpg", links.Small.AbsolutePath, StringComparison.Ordinal);
            Assert.Matches("X-Amz-Expires=(3600|3599)(&|$)", links.Large.Query);
            Assert.Contains("X-Amz-Signature=", links.Large.Query, StringComparison.Ordinal);
            Assert.DoesNotContain(Secret, links.Large.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AFailureIsAnAnswerAndLogsNoKeyAsync()
    {
        foreach (var respond in new Func<HttpResponseMessage>[]
        {
            () => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new ByteArrayContent([]) },
            () => throw new HttpRequestException("no route to " + Key)
        })
        {
            var (storage, _, logs, client) = Create(respond);
            using (client)
            {
                Assert.False(await storage.SaveAsync(Key, Photo, CancellationToken.None));
                Assert.False(await storage.DeleteAsync(Key, CancellationToken.None));
            }

            Assert.Equal(2, logs.Lines.Count);
            Assert.All(logs.Lines, line => Assert.DoesNotContain(Key, line, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void SettingsComeTogetherOrNotAtAll()
    {
        Assert.Null(R2Options.Create(null, "", " ", null));
        foreach (var (account, bucket, id, secret) in new (string?, string?, string?, string?)[]
        {
            (Account, "wecan-photos", "id", null), (null, "wecan-photos", "id", Secret),
            ("https://example.com", "wecan-photos", "id", Secret), (Account, "Photos/x", "id", Secret)
        })
        {
            Assert.Throws<InvalidOperationException>(() => R2Options.Create(account, bucket, id, secret));
        }

        Assert.DoesNotContain(Secret, R2Options.Create(Account, "wecan-photos", "id", Secret)!.ToString(),
            StringComparison.Ordinal);
    }
}
