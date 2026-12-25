using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Notifications.PhoneAlerts;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;

/// <summary>Sends alerts to iPhones and Android phones through Firebase Cloud Messaging (decision 0009).</summary>
/// <remarks>
/// Each alert is one attempt with a short timeout. What waits is kept in the database, so trying again is not done here.
/// Logs hold the HTTP status only, never a phone, a record or Google's answer.
/// </remarks>
internal sealed partial class FirebaseAlertSender(HttpClient client, FirebaseSettings settings,
    GoogleAccessTokens tokens, TimeProvider clock, ILogger<FirebaseAlertSender> logger, TimeSpan? timeout = null)
    : IPhoneAlertSender
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly AlertDelivery Unavailable = new(AlertOutcome.Unavailable);

    private readonly Uri endpoint = new($"https://fcm.googleapis.com/v1/projects/{settings.ProjectId}/messages:send");

    public bool IsAvailable => true;

    public async Task<AlertDelivery> SendAsync(AlertMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? DefaultTimeout);
        try
        {
            if (await tokens.GetAsync(deadline.Token) is not { } token)
            {
                return Unavailable;
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(FirebaseMessage.From(message, clock.GetUtcNow()))
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, deadline.Token);
            return await ReadAsync(response, token, deadline.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(logger);
            return Unavailable;
        }
        catch (HttpRequestException)
        {
            LogUnreachable(logger);
            return Unavailable;
        }
    }

    private async Task<AlertDelivery> ReadAsync(HttpResponseMessage response, string token,
        CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return new AlertDelivery(AlertOutcome.Sent);
        }

        // A 404 also answers for a wrong project. Only the named reason makes a phone forgotten.
        if (response.StatusCode == HttpStatusCode.NotFound && await IsUnregisteredAsync(response, cancellationToken))
        {
            return new AlertDelivery(AlertOutcome.PhoneGone);
        }

        LogRejected(logger, (int)response.StatusCode);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            tokens.Drop(token);
        }

        // A refused service account or a wrong project is put right by the operator, so the alert waits for that too.
        return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
            or HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout
            || (int)response.StatusCode >= 500
                ? new AlertDelivery(AlertOutcome.Unavailable, RetryAfter(response))
                : new AlertDelivery(AlertOutcome.Refused);
    }

    private TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter is { } asked ? asked.Delta ?? asked.Date - clock.GetUtcNow() : null;

    /// <summary>Whether <c>error.details</c> names the code <c>UNREGISTERED</c>.</summary>
    private static async Task<bool> IsUnregisteredAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var answer = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            return answer.RootElement.ValueKind == JsonValueKind.Object
                && answer.RootElement.TryGetProperty("error", out var error)
                && error.ValueKind == JsonValueKind.Object
                && error.TryGetProperty("details", out var details)
                && details.ValueKind == JsonValueKind.Array
                && details.EnumerateArray().Any(detail => detail.ValueKind == JsonValueKind.Object
                    && detail.TryGetProperty("errorCode", out var code)
                    && code.ValueKind == JsonValueKind.String && code.ValueEquals("UNREGISTERED"));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service refused an alert with status {Status}.")]
    private static partial void LogRejected(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service did not answer in time.")]
    private static partial void LogTimedOut(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The push service could not be reached.")]
    private static partial void LogUnreachable(ILogger logger);
}
