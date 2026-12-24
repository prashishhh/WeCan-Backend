using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Phone sign-up end to end: codes over WhatsApp, the same steps as email, and one account per number.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PhoneRegistrationTests
{
    [Fact]
    public async Task PhoneSignUpCreatesAnAccountWithTheVerifiedNumberAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var phone = NewPhone();
        var username = NewUsername();

        // Typed with spaces and dashes; stored, sent and shown in one canonical form.
        using var started = await StartPhoneAsync(client, $"{phone[..4]} {phone[4..7]}-{phone[7..10]}-{phone[10..]}");
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var body = await ReadObjectAsync(started);
        Assert.Equal("whatsapp", body["deliveryChannel"]!.GetValue<string>());
        Assert.Equal($"+977 ******{phone[^2..]}", body["maskedDestination"]!.GetValue<string>());
        Assert.Equal("verifyOtp", body["nextStep"]!.GetValue<string>());
        Assert.DoesNotContain(phone[4..], body.ToJsonString(), StringComparison.Ordinal);
        var id = Guid.Parse(body["registrationId"]!.GetValue<string>());
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND method = 2 AND destination = $2",
            id, phone));
        Assert.Equal(phone, Assert.Single(api.PhoneSender.Sent).Number);
        Assert.Empty(api.Sender.Sent);

        using var verified = await VerifyAsync(client, id, api.PhoneSender.LastCodeFor(phone));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        var token = (await ReadObjectAsync(verified))["registrationToken"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", token);
        await FinishStepsAsync(client, username);

        using var created = await CompleteAsync(client);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id
            WHERE u.phone_number = $1 AND u.phone_number_confirmed AND u.email IS NULL AND NOT u.email_confirmed
              AND u.status = 1 AND u.username = $2 AND u.password_hash IS NOT NULL AND u.password_hash <> $3
            """, phone, username, StrongPassword));
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));

        // Each WhatsApp message is paid, so a phone sign-up is not welcomed by message; nothing goes by email either.
        Assert.Single(api.PhoneSender.Sent);
        Assert.Empty(api.Sender.Welcomed);
    }

    [Fact]
    public async Task RegisteredNumberIsSentToSignInOnlyAfterVerificationAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var phone = NewPhone();
        await AuthenticateByPhoneAsync(api, client, phone);
        await FinishStepsAsync(client, NewUsername());
        using var created = await CompleteAsync(client);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        api.Clock.Advance(TimeSpan.FromMinutes(2));

        // Before verification the response matches a new number's exactly, apart from the reference.
        using var anonymous = api.Host.CreateClient();
        using var again = await StartPhoneAsync(anonymous, phone[..4] + " " + phone[4..]);
        Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        var body = await ReadObjectAsync(again);
        Assert.Equal(["registrationId", "maskedDestination", "deliveryChannel", "nextStep", "otpExpiresInSeconds",
            "resendAvailableInSeconds"], body.Select(property => property.Key));

        using var verified = await VerifyAsync(anonymous,
            Guid.Parse(body["registrationId"]!.GetValue<string>()), api.PhoneSender.LastCodeFor(phone));
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"status":"accountExists","nextStep":"signIn"}"""),
            await ReadObjectAsync(verified)));
    }

    [Fact]
    public async Task ResendUsesWhatsAppAndEndsTheEarlierCodeAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var phone = NewPhone();
        using var started = await StartPhoneAsync(client, phone);
        var id = Guid.Parse((await ReadObjectAsync(started))["registrationId"]!.GetValue<string>());
        var first = api.PhoneSender.LastCodeFor(phone);

        api.Clock.Advance(TimeSpan.FromSeconds(61));
        using var resent = await ResendAsync(client, id);
        Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        Assert.Equal("whatsapp", (await ReadObjectAsync(resent))["deliveryChannel"]!.GetValue<string>());
        Assert.Equal(2, api.PhoneSender.Sent.Count(sent => sent.Number == phone));
        Assert.Empty(api.Sender.Sent);
        var second = api.PhoneSender.LastCodeFor(phone);

        if (first != second)
        {
            using var stale = await VerifyAsync(client, id, first);
            await AssertProblemAsync(stale, HttpStatusCode.BadRequest, "invalid_or_expired_code");
        }

        using var verified = await VerifyAsync(client, id, second);
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
    }

    [Fact]
    public async Task RetriedPhoneStartReplaysTheWhatsAppResponseAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var phone = NewPhone();
        var key = Guid.NewGuid().ToString("N");

        using var first = await StartPhoneAsync(client, phone, key);
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        using var retry = await StartPhoneAsync(client, phone[..4] + " " + phone[4..], key);
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        var original = await ReadObjectAsync(first);
        var replayed = await ReadObjectAsync(retry);
        Assert.Equal(original["registrationId"]!.GetValue<Guid>(), replayed["registrationId"]!.GetValue<Guid>());
        Assert.Equal("whatsapp", replayed["deliveryChannel"]!.GetValue<string>());
        Assert.Equal(original["maskedDestination"]!.GetValue<string>(), replayed["maskedDestination"]!.GetValue<string>());
        Assert.Single(api.PhoneSender.Sent);
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.registration_idempotency WHERE registration_id = $1 AND delivery_channel = 2",
            original["registrationId"]!.GetValue<Guid>()));
    }

    [Fact]
    public async Task EverySpellingOfANumberSharesOneSendQuotaAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var phone = NewPhone();
        using var first = await StartPhoneAsync(client, phone);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);

        using var again = await StartPhoneAsync(client, $"{phone[..4]} ({phone[4..7]}) {phone[7..]}");
        await AssertProblemAsync(again, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Single(api.PhoneSender.Sent);
    }

    [Theory]
    [InlineData("9841234567")]
    [InlineData("+977 1 4123456")]
    [InlineData("+977 984 CALL NOW")]
    [InlineData("+977 984 123 4567 ext 12")]
    [InlineData("person@example.com")]
    public async Task UnusableNumbersAreRefusedWithoutSendingAsync(string number)
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var response = await StartPhoneAsync(client, number);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.PhoneSender.Sent);
    }

    [Theory]
    [InlineData("""{"method":"phone","email":"person@example.com"}""")]
    [InlineData("""{"method":"phone","phoneNumber":"+9779841234567","email":"person@example.com"}""")]
    [InlineData("""{"method":"phone"}""")]
    public async Task PhoneNeedsExactlyANumberAsync(string json)
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var response = await PostAsync(client, StartRoute, json);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(api.PhoneSender.Sent);
        Assert.Empty(api.Sender.Sent);
    }

    [Fact]
    public async Task UsedUpDailyBudgetStopsWhatsAppCodesAsync()
    {
        // A key of its own gives this host its own budget counter, set to one message a day.
        await using var api = new RegistrationApi(null,
            ("Registration:VerificationKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))),
            ("WhatsApp:AccessToken", "unused"), ("WhatsApp:PhoneNumberId", "1"),
            ("WhatsApp:TemplateName", "wecan_verification_code"), ("WhatsApp:DailyMessageLimit", "1"));
        // The configured cap applies; only the sender is replaced, so nothing reaches Meta.
        await using var host = api.Root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IPhoneCodeSender>(api.PhoneSender)));
        using var client = host.CreateClient();

        using var first = await StartPhoneAsync(client, NewPhone());
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        using var second = await StartPhoneAsync(client, NewPhone());
        await AssertProblemAsync(second, HttpStatusCode.ServiceUnavailable, "delivery_unavailable");
        Assert.Single(api.PhoneSender.Sent);
    }

    [Fact]
    public async Task NumberTakenBeforeCompletionIsAnIdentityConflictAsync()
    {
        await using var api = new RegistrationApi();
        using var other = api.Host.CreateClient();
        var otherName = NewUsername();
        await ReadyAsync(api, other, otherName);
        using var otherCreated = await CompleteAsync(other);
        Assert.Equal(HttpStatusCode.Created, otherCreated.StatusCode);

        using var client = api.Host.CreateClient();
        var phone = NewPhone();
        await AuthenticateByPhoneAsync(api, client, phone);
        await FinishStepsAsync(client, NewUsername());

        // Another account gains the number after this draft was verified, for example through a future change of
        // number. Completion rechecks and refuses instead of sharing the number.
        await OwnerExecuteAsync($"""
            UPDATE wecan.users SET phone_number = '{phone}', phone_number_confirmed = true
            WHERE username = '{otherName}'
            """);
        using var refused = await CompleteAsync(client);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "identity_conflict");
        Assert.Equal(1, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE phone_number = $1", phone));
    }

    // Details, username and the required consents: the same steps as an email sign-up.
    private static async Task FinishStepsAsync(HttpClient client, string username)
    {
        using var details = await PutAsync(client, Details, AdultDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var selection = await PutAsync(client, Selection, new JsonObject { ["username"] = username }.ToJsonString());
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        using var consents = await PutAsync(client, Consents, RequiredDecisions(await DocumentsAsync(client)));
        Assert.Equal(HttpStatusCode.OK, consents.StatusCode);
    }
}
