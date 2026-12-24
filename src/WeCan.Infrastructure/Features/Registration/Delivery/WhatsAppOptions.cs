using System.Text.RegularExpressions;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>
/// Settings for the WhatsApp Cloud API. The access token comes from the environment, never from source control.
/// </summary>
/// <remarks>
/// Every value that becomes part of the request address is checked against a strict pattern when the API starts, so
/// configuration cannot point requests anywhere but Meta's Graph API.
/// </remarks>
internal sealed partial class WhatsAppOptions
{
    /// <summary>The Graph API version used when none is configured.</summary>
    internal const string DefaultApiVersion = "v26.0";

    /// <summary>The template language used when none is configured.</summary>
    internal const string DefaultTemplateLanguage = "en_US";

    /// <summary>Validates every value and fails startup with a message that names the setting, never its value.</summary>
    public WhatsAppOptions(string accessToken, string? phoneNumberId, string? templateName, string? templateLanguage,
        string? apiVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accessToken);
        PhoneNumberId = Require(phoneNumberId, PhoneNumberIdPattern(), "WhatsApp:PhoneNumberId",
            "the numeric phone number id from WhatsApp Manager");
        TemplateName = Require(templateName, TemplateNamePattern(), "WhatsApp:TemplateName",
            "a template name of lowercase letters, digits and underscores");
        TemplateLanguage = Require(string.IsNullOrWhiteSpace(templateLanguage) ? DefaultTemplateLanguage
            : templateLanguage, LanguagePattern(), "WhatsApp:TemplateLanguage", "a language code such as en_US");
        ApiVersion = Require(string.IsNullOrWhiteSpace(apiVersion) ? DefaultApiVersion : apiVersion,
            ApiVersionPattern(), "WhatsApp:ApiVersion", "a Graph API version such as v26.0");
        AccessToken = accessToken;
        Endpoint = new Uri($"https://graph.facebook.com/{ApiVersion}/{PhoneNumberId}/messages");
    }

    /// <summary>The system user access token. Sent only to Meta, in the Authorization header.</summary>
    public string AccessToken { get; }

    /// <summary>The id of the WhatsApp business phone number that sends the codes.</summary>
    public string PhoneNumberId { get; }

    /// <summary>The approved authentication template with a copy-code button.</summary>
    public string TemplateName { get; }

    /// <summary>The language the template was approved in.</summary>
    public string TemplateLanguage { get; }

    /// <summary>The Graph API version, pinned so Meta's changes arrive only when it is raised deliberately.</summary>
    public string ApiVersion { get; }

    /// <summary>The send-message address for the configured phone number.</summary>
    public Uri Endpoint { get; }

    private static string Require(string? value, Regex pattern, string setting, string expected) =>
        value is not null && pattern.IsMatch(value)
            ? value
            : throw new InvalidOperationException($"Configure {setting} as {expected}.");

    [GeneratedRegex("^[0-9]{1,30}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex PhoneNumberIdPattern();

    [GeneratedRegex("^[a-z0-9_]{1,512}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex TemplateNamePattern();

    [GeneratedRegex("^[a-z]{2,3}(_[A-Z]{2})?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex LanguagePattern();

    [GeneratedRegex(@"^v[0-9]{1,3}\.[0-9]$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex ApiVersionPattern();
}
