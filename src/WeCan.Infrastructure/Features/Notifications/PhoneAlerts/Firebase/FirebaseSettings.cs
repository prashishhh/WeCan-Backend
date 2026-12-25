using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;

/// <summary>
/// The service account that sends alerts through Firebase Cloud Messaging, read and checked at startup so that a broken
/// file stops the server instead of failing at the first alert.
/// </summary>
/// <param name="ProjectId">The Firebase project of the app.</param>
/// <param name="AccountEmail">The name of the service account.</param>
/// <param name="SigningKey">The private key of the service account, with its key identifier.</param>
internal sealed record FirebaseSettings(string ProjectId, string AccountEmail, RsaSecurityKey SigningKey)
{
    /// <summary>Reads the key file of a service account. No message repeats anything from the file.</summary>
    /// <param name="path">The file that the Google Cloud console offers when a key is made.</param>
    public static FirebaseSettings Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidOperationException("Push:CredentialsPath does not name a readable file.");
        }

        string? type, project, email, keyId, pem;
        try
        {
            using var file = JsonDocument.Parse(File.ReadAllBytes(path));
            type = Text(file.RootElement, "type");
            project = Text(file.RootElement, "project_id");
            email = Text(file.RootElement, "client_email");
            keyId = Text(file.RootElement, "private_key_id");
            pem = Text(file.RootElement, "private_key");
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("Push:CredentialsPath does not name a JSON file.");
        }

        if (type != "service_account" || !IsProjectId(project) || string.IsNullOrWhiteSpace(email)
            || string.IsNullOrWhiteSpace(keyId) || string.IsNullOrWhiteSpace(pem))
        {
            throw new InvalidOperationException("Push:CredentialsPath does not name the key of a service account.");
        }

        var key = RSA.Create();
        try
        {
            key.ImportFromPem(pem);
        }
        catch (Exception failure) when (failure is ArgumentException or CryptographicException)
        {
            key.Dispose();
            throw new InvalidOperationException("The file of Push:CredentialsPath holds no private key.");
        }

        return new FirebaseSettings(project!, email, new RsaSecurityKey(key) { KeyId = keyId });
    }

    private static string? Text(JsonElement file, string name) =>
        file.ValueKind == JsonValueKind.Object && file.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    // The identifier becomes a part of the address that alerts are sent to.
    private static bool IsProjectId(string? value) =>
        value is { Length: >= 6 and <= 30 } && value.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');
}
