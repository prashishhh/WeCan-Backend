using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Members of the team with a password and an authenticator app, and the calls of the staff dashboard.</summary>
internal static class StaffApi
{
    public const string Sessions = "/api/v1/staff/sessions";
    public const string CurrentSession = "/api/v1/staff/sessions/current";
    public const string Confirmation = "/api/v1/staff/sessions/current/confirmation";
    public const string OpenInvitation = "/api/v1/staff/invitations/open";
    public const string AcceptInvitation = "/api/v1/staff/invitations/accept";
    public const string Members = "/api/v1/staff/members";

    /// <summary>One time step of an authenticator app. After it a new code shows.</summary>
    public static readonly TimeSpan NextCode = TimeSpan.FromSeconds(30);

    /// <summary>A member of the team as the person holds it: address, authenticator secret and signed-in browser.</summary>
    internal sealed record Person(Guid Id, string Email, byte[] Secret, HttpClient Client) : IDisposable
    {
        public void Dispose() => Client.Dispose();
    }

    /// <summary>An address of its own for every call, so the attempt limits of tests stay apart.</summary>
    public static string NewStaffAddress() => $"staff.{Guid.NewGuid():N}@example.com";

    public static HttpClient Browser(SignInApi api) => TokenServerHost.Client(api.Registration.Host);

    public static Task<HttpResponseMessage> PostAsync(HttpClient client, string route, JsonObject body) =>
        client.PostAsJsonAsync(new Uri(route, UriKind.Relative), body);

    /// <summary>The code that the person's authenticator app shows now.</summary>
    public static string Code(SignInApi api, byte[] secret) =>
        AuthenticatorCode.At(secret, api.Registration.Clock.GetUtcNow());

    /// <summary>Reads the secret that the setup page shows, as an authenticator app does.</summary>
    public static byte[] ReadSecret(string text)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(text.Select(character =>
            Convert.ToString(alphabet.IndexOf(character, StringComparison.Ordinal), 2).PadLeft(5, '0')));
        return [.. Enumerable.Range(0, bits.Length / 8).Select(index => Convert.ToByte(bits.Substring(index * 8, 8), 2))];
    }

    /// <summary>
    /// Adds an invited account the way the server command leaves it, and returns the secret of its link. The owner adds
    /// it, because the first manager can only be created once per database.
    /// </summary>
    public static async Task<(Guid Id, string Email, string Token)> InvitedAsync(SignInApi api, StaffRole role)
    {
        var id = Guid.CreateVersion7();
        var email = NewStaffAddress();
        var token = StaffRules.GenerateToken();
        var now = api.Registration.Clock.GetUtcNow();
        var hasher = api.Registration.Host.Services.GetRequiredService<IVerificationHasher>();
        await OwnerAsync("""
            INSERT INTO wecan.staff_accounts (id, email, normalized_email, name, role, created_at)
            VALUES ($1, $2, upper($2), 'Test Member', $3, $4)
            """, id, email, (short)role, now);
        await OwnerAsync("""
            INSERT INTO wecan.staff_invitations (id, staff_id, token_verifier, created_at, expires_at)
            VALUES (gen_random_uuid(), $1, $2, $3, $4)
            """, id, hasher.StaffInvitationVerifier(token), now, now + StaffRules.InvitationLifetime);
        return (id, email, token);
    }

    /// <summary>Opens and uses an invitation as the setup page does, and returns the authenticator secret.</summary>
    public static async Task<byte[]> SetUpAsync(SignInApi api, HttpClient browser, string token)
    {
        using var opened = await PostAsync(browser, OpenInvitation, new JsonObject { ["token"] = token });
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        var secret = ReadSecret((await RegistrationApi.ReadObjectAsync(opened))["authenticatorSecret"]!.GetValue<string>());
        using var accepted = await PostAsync(browser, AcceptInvitation, new JsonObject
        {
            ["token"] = token,
            ["password"] = StrongPassword,
            ["code"] = Code(api, secret)
        });
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
        return secret;
    }

    public static Task<HttpResponseMessage> SignInAsync(HttpClient browser, string email, string code,
        string password = StrongPassword) => PostAsync(browser, Sessions, new JsonObject
        {
            ["email"] = email,
            ["password"] = password,
            ["code"] = code
        });

    /// <summary>A signed-in member of the team, through the real setup and sign-in.</summary>
    public static async Task<Person> StaffAsync(SignInApi api, StaffRole role = StaffRole.Staff)
    {
        var (id, email, token) = await InvitedAsync(api, role);
        var browser = Browser(api);
        var secret = await SetUpAsync(api, browser, token);
        await SignInAgainAsync(api, browser, email, secret);
        return new Person(id, email, secret, browser);
    }

    public static Task<Person> ManagerAsync(SignInApi api) => StaffAsync(api, StaffRole.Manager);

    /// <summary>Signs in with the next code and keeps the new bearer in the browser.</summary>
    public static async Task SignInAgainAsync(SignInApi api, HttpClient browser, string email, byte[] secret)
    {
        api.Registration.Clock.Advance(NextCode);
        using var response = await SignInAsync(browser, email, Code(api, secret));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = (await RegistrationApi.ReadObjectAsync(response))["token"]!.GetValue<string>();
        browser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>The body of an invitation to the team.</summary>
    public static JsonObject Invitation(string email, string role = "staff", string? username = null) => new()
    {
        ["email"] = email,
        ["name"] = "Sita Rai",
        ["role"] = role,
        ["reason"] = "Joins the review team",
        ["username"] = username,
        ["hasNoAccount"] = username is null
    };

    public static JsonObject Reason(string reason = "Lost phone") => new() { ["reason"] = reason };

    /// <summary>The secret at the end of the newest invitation link to this address.</summary>
    public static string LinkToken(SignInApi api, string email)
    {
        var link = api.Registration.Sender.StaffInvitations.Last(sent => sent.Email == email).Link;
        Assert.Equal("https://staff.wecan.test/invitation", link.GetLeftPart(UriPartial.Query));
        return link.Fragment[1..];
    }

    /// <summary>The recorded actions about a staff account or by it, oldest first, as "kind staff reason".</summary>
    public static async Task<List<(short Kind, Guid? By, string? Reason)>> ActionsAsync(Guid staffId)
    {
        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var command = owner.CreateCommand("""
            SELECT kind, staff_id, reason FROM wecan.staff_actions
            WHERE coalesce(subject_staff_id, staff_id) = $1 ORDER BY created_at, id
            """);
        command.Parameters.AddWithValue(staffId);
        var actions = new List<(short, Guid?, string?)>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            actions.Add((reader.GetInt16(0), await reader.IsDBNullAsync(1) ? null : reader.GetGuid(1),
                await reader.IsDBNullAsync(2) ? null : reader.GetString(2)));
        }

        return actions;
    }

    /// <summary>
    /// Asserts what every staff route refuses: no bearer, an unknown one, and an app account with every scope.
    /// </summary>
    public static async Task AssertStaffOnlyAsync(SignInApi api, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        using (var anonymous = Browser(api))
        {
            await RefusedAsync(anonymous, HttpStatusCode.Unauthorized, "unauthenticated");
            anonymous.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", StaffRules.GenerateToken());
            await RefusedAsync(anonymous, HttpStatusCode.Unauthorized, "unauthenticated");
        }

        var (app, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (app)
        {
            await RefusedAsync(app, HttpStatusCode.Unauthorized, "unauthenticated");
        }

        async Task RefusedAsync(HttpClient client, HttpStatusCode status, string code)
        {
            using var response = await call(client);
            await DiscoveryProfileApi.AssertProblemAsync(response, status, code);
        }
    }

    /// <summary>Asserts that staff who are not managers are refused, and that a manager needs a recent code.</summary>
    public static async Task AssertManagerOnlyAsync(SignInApi api, Func<HttpClient, Task<HttpResponseMessage>> call,
        bool sensitive = true)
    {
        await AssertStaffOnlyAsync(api, call);
        using var staff = await StaffAsync(api);
        using (var refused = await call(staff.Client))
        {
            await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Forbidden, "forbidden");
        }

        if (!sensitive)
        {
            return;
        }

        using var manager = await ManagerAsync(api);
        api.Registration.Clock.Advance(StaffRules.ConfirmedFor);
        using var late = await call(manager.Client);
        await DiscoveryProfileApi.AssertProblemAsync(late, HttpStatusCode.Forbidden, "confirmation_required");
    }

    /// <summary>Runs a statement as the owner, only to arrange data.</summary>
    public static async Task OwnerAsync(string sql, params object[] values)
    {
        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var command = owner.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        await command.ExecuteNonQueryAsync();
    }

    /// <summary>One value as the owner, only to check what was stored.</summary>
    public static async Task<T> OwnerScalarAsync<T>(string sql, params object[] values)
    {
        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var command = owner.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }

        return (T)(await command.ExecuteScalarAsync())!;
    }
}
