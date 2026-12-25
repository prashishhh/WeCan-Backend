using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace WeCan.Api.IntegrationTests;

/// <summary>The calls of a manager to the feature switches, and the way back to closed ones.</summary>
internal static class FeatureSwitchDeskApi
{
    public const string Switches = "/api/v1/staff/features";

    public static Task<HttpResponseMessage> SetAsync(HttpClient client, string feature, bool isOn,
        string? confirm = null, string reason = "Launch day") =>
        client.PutAsJsonAsync(new Uri($"{Switches}/{feature}", UriKind.Relative),
            new JsonObject { ["isOn"] = isOn, ["confirm"] = confirm ?? feature, ["reason"] = reason });

    /// <summary>Closes everything the way an operator does on the server, so that no other test finds a feature open.</summary>
    public static Task CloseAllAsync(SignInApi api) => StaffApi.OwnerAsync(
        "UPDATE wecan.feature_switches SET is_on = false, changed_at = $1 WHERE is_on",
        api.Registration.Clock.GetUtcNow().AddSeconds(1));
}
