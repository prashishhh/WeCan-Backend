using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>
/// Sends verification codes through Meta's WhatsApp Cloud API as an approved authentication template with a
/// copy-code button.
/// </summary>
/// <remarks>
/// <para>
/// Meta fixes the wording of authentication templates, adds the "do not share this code" line and shows the expiry
/// set on the template, which must be 5 minutes to match <see cref="OneTimeCode.Lifetime"/>. The code appears twice
/// in the request: once for the message body and once for the copy-code button.
/// </para>
/// <para>
/// Each send is a single attempt with a short timeout. A failed attempt reports the code as undelivered instead of
/// retrying, so a slow provider can never cause a duplicate paid message. Logs record only the HTTP status, never the
/// number, the code, the token or Meta's response body, which can echo the number.
/// </para>
/// </remarks>
internal sealed partial class MetaWhatsAppCodeSender(
    HttpClient client,
    WhatsAppOptions options,
    ILogger<MetaWhatsAppCodeSender> logger,
    TimeSpan? timeout = null) : IPhoneCodeSender
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public async Task<bool> SendVerificationCodeAsync(string phoneNumber, string code,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(phoneNumber);
        if (!OneTimeCode.IsWellFormed(code))
        {
            throw new ArgumentException("Only six-digit verification codes are sent.", nameof(code));
        }

        var message = new TemplateMessage("whatsapp", "individual", phoneNumber, "template",
            new Template(options.TemplateName, new Language(options.TemplateLanguage),
            [
                new Component("body", null, null, [new Parameter("text", code)]),
                new Component("button", "url", "0", [new Parameter("text", code)])
            ]));
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Endpoint)
        {
            Content = JsonContent.Create(message)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout ?? DefaultTimeout);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }

            LogRejected(logger, (int)response.StatusCode);
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTimedOut(logger);
            return false;
        }
        catch (HttpRequestException)
        {
            LogUnreachable(logger);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp rejected a verification message with status {Status}.")]
    private static partial void LogRejected(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp did not answer a verification message in time.")]
    private static partial void LogTimedOut(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp could not be reached.")]
    private static partial void LogUnreachable(ILogger logger);

    private sealed record TemplateMessage(
        [property: JsonPropertyName("messaging_product")] string MessagingProduct,
        [property: JsonPropertyName("recipient_type")] string RecipientType,
        [property: JsonPropertyName("to")] string To,
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("template")] Template Template);

    private sealed record Template(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("language")] Language Language,
        [property: JsonPropertyName("components")] Component[] Components);

    private sealed record Language([property: JsonPropertyName("code")] string Code);

    private sealed record Component(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("sub_type"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? SubType,
        [property: JsonPropertyName("index"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Index,
        [property: JsonPropertyName("parameters")] Parameter[] Parameters);

    private sealed record Parameter(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("text")] string Text);
}
