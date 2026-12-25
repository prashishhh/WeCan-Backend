using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Application.Features.Notifications.SendPhoneAlerts;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls about phones and their alerts, with a stand-in for the push service.</summary>
internal static class PhonesApi
{
    public const string Settings = "/api/v1/notifications/settings";

    private static readonly string[] Switches =
        ["messages", "requests", "invitations", "answers", "changes", "reminders"];

    /// <summary>Remembers what it was given and answers as it is told to.</summary>
    internal sealed class PushService(bool isAvailable = true) : IPhoneAlertSender
    {
        private readonly ConcurrentQueue<AlertMessage> sent = new();

        /// <summary>The answer for a phone. It takes everything unless a test says otherwise.</summary>
        public Func<AlertMessage, AlertDelivery> Answer { get; set; } = _ => new AlertDelivery(AlertOutcome.Sent);

        public IReadOnlyList<AlertMessage> Received => [.. sent];

        public bool IsAvailable => isAvailable;

        public Task<AlertDelivery> SendAsync(AlertMessage message, CancellationToken cancellationToken)
        {
            sent.Enqueue(message);
            return Task.FromResult(Answer(message));
        }
    }

    /// <summary>People who may also chat, with this push service.</summary>
    public static ConnectionsApi People(PushService push) =>
        ChatApi.People(services => services.AddSingleton<IPhoneAlertSender>(push));

    public static Uri Device(Guid installationId) => new($"{Notifications}/devices/{installationId}", UriKind.Relative);

    public static Task<HttpResponseMessage> RegisterAsync(HttpClient client, Guid installationId,
        string? registrationId, string? language = "en") =>
        client.PutAsJsonAsync(Device(installationId),
            new JsonObject { ["registrationId"] = registrationId, ["language"] = language });

    /// <summary>Registers a phone under a name of its own and returns its installation.</summary>
    public static async Task<Guid> PhoneAsync(HttpClient client, string registrationId, string language = "en")
    {
        var installationId = Guid.NewGuid();
        await SafetyApi.DoneAsync(RegisterAsync(client, installationId, registrationId, language));
        return installationId;
    }

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, Guid installationId) =>
        client.DeleteAsync(Device(installationId));

    public static Task<HttpResponseMessage> SettingsAsync(HttpClient client) =>
        client.GetAsync(new Uri(Settings, UriKind.Relative));

    /// <summary>Every switch on, except those named.</summary>
    public static JsonObject AllBut(params string[] off) =>
        new(Switches.Select(name => KeyValuePair.Create(name, (JsonNode?)!off.Contains(name))));

    public static Task<HttpResponseMessage> SaveAsync(HttpClient client, JsonObject settings) =>
        client.PutAsJsonAsync(new Uri(Settings, UriKind.Relative), settings);

    public const string QuietHours = "/api/v1/notifications/quiet-hours";

    /// <summary>Quiet hours that are running when a test starts, at 15:45 in Kathmandu.</summary>
    public static JsonObject Quiet(bool isOn = true, string from = "15:00", string until = "17:00",
        string timeZone = "Asia/Kathmandu") =>
        new() { ["isOn"] = isOn, ["from"] = from, ["until"] = until, ["timeZone"] = timeZone };

    public static Task<HttpResponseMessage> SaveQuietAsync(HttpClient client, JsonObject quiet) =>
        client.PutAsJsonAsync(new Uri(QuietHours, UriKind.Relative), quiet);

    /// <summary>Sends the alerts that are due, as the background service does.</summary>
    public static async Task<int> SendAlertsAsync(this ConnectionsApi people)
    {
        await using var scope = people.Api.Registration.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SendPhoneAlertsHandler>()
            .HandleAsync(CancellationToken.None);
    }

    public static Task<long> WaitingAsync(this ConnectionsApi people) =>
        people.Api.Registration.CountAsync("SELECT count(*) FROM wecan.phone_alerts");

    public static Task<long> PhonesOfAsync(this ConnectionsApi people, Guid userId) =>
        people.Api.Registration.CountAsync("SELECT count(*) FROM wecan.push_devices WHERE user_id = $1", userId);
}
