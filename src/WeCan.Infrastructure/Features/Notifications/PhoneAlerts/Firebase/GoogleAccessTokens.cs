using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;

/// <summary>Access tokens of the service account, each good for about an hour and for sending alerts only.</summary>
/// <remarks>
/// The service account proves itself with a statement that it signs (RFC 7523), so its key never leaves this server. One
/// token is shared by everything that is sent until shortly before it ends.
/// </remarks>
internal sealed partial class GoogleAccessTokens(HttpClient client, FirebaseSettings settings, TimeProvider clock,
    ILogger<GoogleAccessTokens> logger) : IDisposable
{
    internal static readonly Uri Endpoint = new("https://oauth2.googleapis.com/token");
    internal const string Scope = "https://www.googleapis.com/auth/firebase.messaging";

    private const string Grant = "urn:ietf:params:oauth:grant-type:jwt-bearer";
    private static readonly TimeSpan StatementLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RenewedBefore = TimeSpan.FromMinutes(5);

    // The clocks of two servers differ a little, and a statement from the future is refused.
    private static readonly TimeSpan ClockDifference = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim turn = new(1, 1);
    private Token? current;

    /// <summary>A token that can be used now, or null when Google did not give one.</summary>
    public async Task<string?> GetAsync(CancellationToken cancellationToken)
    {
        if (Usable() is { } ready)
        {
            return ready;
        }

        await turn.WaitAsync(cancellationToken);
        try
        {
            if (Usable() is { } renewed)
            {
                return renewed;
            }

            current = await RequestAsync(cancellationToken);
            return current?.Value;
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>Drops a token that was refused, so the next alert asks for another one.</summary>
    public void Drop(string token)
    {
        if (current?.Value == token)
        {
            current = null;
        }
    }

    public void Dispose() => turn.Dispose();

    private string? Usable() =>
        current is { } token && token.EndsAt - RenewedBefore > clock.GetUtcNow() ? token.Value : null;

    private async Task<Token?> RequestAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var statement = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.AccountEmail,
            Audience = Endpoint.AbsoluteUri,
            IssuedAt = (now - ClockDifference).UtcDateTime,
            NotBefore = (now - ClockDifference).UtcDateTime,
            Expires = (now + StatementLifetime).UtcDateTime,
            Claims = new Dictionary<string, object> { ["scope"] = Scope },
            SigningCredentials = new SigningCredentials(settings.SigningKey, SecurityAlgorithms.RsaSha256)
        });
        using var content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("grant_type", Grant),
            new KeyValuePair<string, string>("assertion", statement)
        ]);
        try
        {
            using var response = await client.PostAsync(Endpoint, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                LogRefused(logger, (int)response.StatusCode);
                return null;
            }

            var answer = await response.Content.ReadFromJsonAsync<Answer>(cancellationToken);
            if (answer is not { AccessToken: { Length: > 0 } value, ExpiresIn: > 0 })
            {
                LogUnreadable(logger);
                return null;
            }

            return new Token(value, now + TimeSpan.FromSeconds(answer.ExpiresIn));
        }
        catch (HttpRequestException)
        {
            LogUnreachable(logger);
            return null;
        }
        catch (JsonException)
        {
            LogUnreadable(logger);
            return null;
        }
    }

    private sealed record Token(string Value, DateTimeOffset EndsAt);

    private sealed record Answer(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    [LoggerMessage(Level = LogLevel.Error, Message = "Google refused the service account for phone alerts with status {Status}.")]
    private static partial void LogRefused(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Google answered the service account for phone alerts with something unreadable.")]
    private static partial void LogUnreadable(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Google could not be reached for an access token.")]
    private static partial void LogUnreachable(ILogger logger);
}
