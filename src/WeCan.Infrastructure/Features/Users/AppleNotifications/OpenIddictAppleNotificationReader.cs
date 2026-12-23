using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Client;
using WeCan.Application.Features.Users.AppleNotifications;

namespace WeCan.Infrastructure.Features.Users.AppleNotifications;

/// <summary>
/// Reads Apple's server-to-server notifications with the keys the OpenIddict client already fetches for Apple sign-in.
/// </summary>
/// <remarks>
/// <para>
/// A notification is a JWS: issued by <c>https://appleid.apple.com</c>, addressed to WeCan's services identifier (or
/// the app's bundle identifier), signed with RS256 by one of the keys Apple publishes, and holding an <c>events</c>
/// claim with the type, the Apple subject and the time. Apple has sent <c>events</c> both as a JSON object and as a
/// string holding one, so both are read. The algorithm is fixed to RS256 and never taken from the token.
/// </para>
/// <para>
/// The token has no expiry. It must have been issued within the last day and not in the future, so a copy cannot be
/// replayed indefinitely; every change it can cause is also safe to repeat. Rejections are logged with a reason only,
/// never the token or the Apple identifier.
/// </para>
/// </remarks>
internal sealed partial class OpenIddictAppleNotificationReader(
    IServiceProvider services,
    TimeProvider clock,
    ILogger<OpenIddictAppleNotificationReader> logger) : IAppleNotificationReader
{
    /// <summary>The largest token accepted. Apple's notifications are well under 2 KB.</summary>
    public const int MaxPayloadLength = 8 * 1024;

    /// <summary>How long after issue a notification is accepted.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private static readonly TimeSpan Skew = TimeSpan.FromMinutes(5);

    private static readonly JsonWebTokenHandler Handler = new() { MapInboundClaims = false };

    public async Task<AppleNotification?> ReadAsync(string payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length > MaxPayloadLength
            || services.GetService<AppleNotificationAudiences>() is not { } audiences)
        {
            return null;
        }

        var registration = await services.GetRequiredService<OpenIddictClientService>()
            .GetClientRegistrationByProviderNameAsync(DependencyInjection.AppleProviderName, cancellationToken);
        var configuration = await (registration.ConfigurationManager
                ?? throw new InvalidOperationException("The Apple registration has no configuration manager."))
            .GetConfigurationAsync(cancellationToken);
        var issuer = configuration.Issuer?.OriginalString.TrimEnd('/')
            ?? throw new InvalidOperationException("Apple's configuration names no issuer.");

        var result = await Handler.ValidateTokenAsync(payload, new TokenValidationParameters
        {
            ValidIssuers = [issuer, issuer + "/"],
            ValidAudiences = audiences.Values,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            RequireSignedTokens = true,
            // Apple's notifications carry no expiry; their age is checked below from the issue time.
            RequireExpirationTime = false,
            ValidateLifetime = false
        });
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token)
        {
            LogRejected(logger, "signature, issuer or audience");
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (token.IssuedAt == DateTime.MinValue || token.IssuedAt > now + Skew || token.IssuedAt < now - MaxAge)
        {
            LogRejected(logger, "issue time");
            return null;
        }

        if (ReadEvent(token) is not { } notification)
        {
            LogRejected(logger, "event");
            return null;
        }

        return notification;
    }

    // The signature covers the encoded payload, so the payload is parsed directly once the token is valid.
    private static AppleNotification? ReadEvent(JsonWebToken token)
    {
        try
        {
            using var payload = JsonDocument.Parse(Base64UrlEncoder.DecodeBytes(token.EncodedPayload));
            if (!payload.RootElement.TryGetProperty("events", out var events))
            {
                return null;
            }

            using var parsed = events.ValueKind == JsonValueKind.String
                ? JsonDocument.Parse(events.GetString()!)
                : null;
            var body = parsed?.RootElement ?? events;
            if (body.ValueKind != JsonValueKind.Object
                || !body.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String
                || !body.TryGetProperty("sub", out var sub) || sub.ValueKind != JsonValueKind.String
                || sub.GetString() is not { Length: > 0 and <= 255 } subject)
            {
                return null;
            }

            return new AppleNotification(type.GetString() switch
            {
                "email-enabled" => AppleNotificationType.EmailEnabled,
                "email-disabled" => AppleNotificationType.EmailDisabled,
                "consent-revoked" => AppleNotificationType.ConsentRevoked,
                // Apple's documentation says account-delete; deliveries have been seen with account-deleted.
                "account-delete" or "account-deleted" => AppleNotificationType.AppleIdDeleted,
                _ => AppleNotificationType.Other
            }, subject);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    [LoggerMessage(EventId = 4202, Level = LogLevel.Warning, Message = "An Apple notification was rejected: {Reason}.")]
    private static partial void LogRejected(ILogger logger, string reason);
}
