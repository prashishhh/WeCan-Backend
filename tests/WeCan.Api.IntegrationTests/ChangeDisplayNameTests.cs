using System.Net;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ChangeDisplayName: the caller's own public name, once every 14 days, never the full name.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChangeDisplayNameTests
{
    private static Task<long> ChangesAsync(RegistrationApi api, Guid userId) => api.CountAsync(
        "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = $2",
        userId, AccountEvents.DisplayNameChanged);

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, email, userId) = await SignedInAsync(api);
        using (client)
        {
            var fullName = await api.Registration.ScalarAsync<string>(
                "SELECT full_name FROM wecan.user_profiles WHERE user_id = $1", userId);
            var now = api.Registration.Clock.GetUtcNow();

            // Nepali script, spaces and emoji are welcome; surrounding spaces are trimmed.
            using var response = await DisplayNameAsync(client, "  प्रकाश 🌄 Runner ");

            var body = await OkAsync(response);
            Assert.Equal("प्रकाश 🌄 Runner", body["displayName"]!.GetValue<string>());
            Assert.Equal(now + NameChangeRules.DisplayNameCooldown, body["nextChangeAt"]!.GetValue<DateTimeOffset>());
            Assert.Equal(1, await api.Registration.CountAsync("""
                SELECT count(*) FROM wecan.user_profiles
                WHERE user_id = $1 AND display_name = 'प्रकाश 🌄 Runner' AND display_name_changed_at = $2
                  AND full_name = $3
                """, userId, now, fullName));
            Assert.Equal(1, await ChangesAsync(api.Registration, userId));

            using var read = await ReadAsync(client);
            Assert.Equal("प्रकाश 🌄 Runner", (await OkAsync(read))["displayName"]!.GetValue<string>());

            // Saving the same name again is no change and starts no new wait.
            api.Registration.Clock.Advance(TimeSpan.FromDays(1));
            using var nextDay = await ClientAsync(api, email);
            using var same = await DisplayNameAsync(nextDay, "प्रकाश 🌄 Runner");
            Assert.Equal(now + NameChangeRules.DisplayNameCooldown,
                (await OkAsync(same))["nextChangeAt"]!.GetValue<DateTimeOffset>());
            Assert.Equal(1, await ChangesAsync(api.Registration, userId));

            // After 14 days it may change again.
            api.Registration.Clock.Advance(NameChangeRules.DisplayNameCooldown);
            using var renewed = await ClientAsync(api, email);
            using var later = await DisplayNameAsync(renewed, "Prakash");
            Assert.Equal("Prakash", (await OkAsync(later))["displayName"]!.GetValue<string>());
            Assert.Equal(2, await ChangesAsync(api.Registration, userId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();

        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await DisplayNameAsync(anonymous, "Someone");
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        // Reading needs profile:read; changing needs profile:edit.
        var (reader, _, readerId) = await SignedInAsync(api, "profile:read offline_access");
        using (reader)
        {
            using var unscoped = await DisplayNameAsync(reader, "Someone");
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
            Assert.Equal(0, await ChangesAsync(api.Registration, readerId));
        }

        var (client, email, userId) = await SignedInAsync(api);
        using (client)
        {
            var original = await api.Registration.ScalarAsync<string>(
                "SELECT display_name FROM wecan.user_profiles WHERE user_id = $1", userId);

            // Empty, too long, or hidden characters.
            foreach (var invalid in new[] { "   ", new string('a', 51), "Admin\u202Eevil", "\u200Dx" })
            {
                using var refused = await DisplayNameAsync(client, invalid);
                Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
                Assert.Equal("invalid_display_name",
                    (await RegistrationApi.ReadObjectAsync(refused))["code"]!.GetValue<string>());
            }

            // A second change within 14 days.
            var now = api.Registration.Clock.GetUtcNow();
            using var first = await DisplayNameAsync(client, "First");
            await OkAsync(first);
            api.Registration.Clock.Advance(NameChangeRules.DisplayNameCooldown - TimeSpan.FromSeconds(1));
            using var renewed = await ClientAsync(api, email);
            using var second = await DisplayNameAsync(renewed, "Second");
            await AssertTooSoonAsync(second, now + NameChangeRules.DisplayNameCooldown);

            // A suspended account cannot change its name.
            api.Registration.Clock.Advance(TimeSpan.FromSeconds(2));
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
            using var suspended = await DisplayNameAsync(renewed, "Third");
            Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);

            Assert.NotEqual("First", original);
            Assert.Equal("First", await api.Registration.ScalarAsync<string>(
                "SELECT display_name FROM wecan.user_profiles WHERE user_id = $1", userId));
            Assert.Equal(1, await ChangesAsync(api.Registration, userId));
        }
    }
}
