using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls the forgot-password routes as the app does and waits for the codes sent in the background.</summary>
internal static class PasswordResetApi
{
    public const string StartRoute = "/api/v1/password-reset/start";
    public const string VerifyRoute = "/api/v1/password-reset/verify-otp";
    public const string CompleteRoute = "/api/v1/password-reset/complete";

    /// <summary>A password that passes every rule and differs from <c>StrongPassword</c>.</summary>
    public const string NewPassword = "a brand new passphrase for wecan";

    public static Task<HttpResponseMessage> StartAsync(HttpClient client, string login) =>
        RegistrationApi.PostAsync(client, StartRoute, new JsonObject { ["login"] = login }.ToJsonString());

    public static Task<HttpResponseMessage> VerifyAsync(HttpClient client, Guid resetId, string otp) =>
        RegistrationApi.PostAsync(client, VerifyRoute,
            new JsonObject { ["resetId"] = resetId, ["otp"] = otp }.ToJsonString());

    public static Task<HttpResponseMessage> CompleteAsync(HttpClient client, string resetToken,
        string password = NewPassword) =>
        RegistrationApi.PostAsync(client, CompleteRoute,
            new JsonObject { ["resetToken"] = resetToken, ["password"] = password }.ToJsonString());

    /// <summary>Starts a reset and returns its identifier, asserting the accepted answer.</summary>
    public static async Task<Guid> StartedAsync(HttpClient client, string login)
    {
        using var response = await StartAsync(client, login);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await RegistrationApi.ReadObjectAsync(response))["resetId"]!.GetValue<Guid>();
    }

    /// <summary>Checks a code and returns the reset token, asserting success.</summary>
    public static async Task<string> TokenAsync(HttpClient client, Guid resetId, string otp)
    {
        using var response = await VerifyAsync(client, resetId, otp);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await RegistrationApi.ReadObjectAsync(response))["resetToken"]!.GetValue<string>();
    }

    /// <summary>
    /// Registers an email account and moves the clock past the send cooldown that its sign-up code started, since
    /// sign-up and reset codes share one send quota per address.
    /// </summary>
    public static async Task<(string Email, Guid UserId)> AccountAsync(SignInApi api)
    {
        var account = await api.RegisterAsync();
        api.Registration.Clock.Advance(SendQuota.Cooldown);
        return account;
    }

    /// <summary>Registers a phone account and moves the clock past its sign-up code's send cooldown.</summary>
    public static async Task<(string Phone, Guid UserId)> PhoneAccountAsync(SignInApi api)
    {
        var account = await api.RegisterByPhoneAsync();
        api.Registration.Clock.Advance(SendQuota.Cooldown);
        return account;
    }

    /// <summary>Waits for the background sender to email a reset code to the address, and returns it.</summary>
    public static async Task<string> EmailedCodeAsync(RegistrationApi api, string email, int count = 1)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var codes = api.Sender.ResetCodes
                .Where(sent => string.Equals(sent.Email, email, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (codes.Length >= count)
            {
                return codes[count - 1].Code;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("No password reset code was emailed.");
    }

    /// <summary>Waits for the background sender to send a reset code over WhatsApp, and returns it.</summary>
    public static async Task<string> WhatsAppCodeAsync(RegistrationApi api, string number, int previous)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var codes = api.PhoneSender.Sent.Where(sent => sent.Number == number).ToArray();
            if (codes.Length > previous)
            {
                return codes[^1].Code;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("No password reset code was sent over WhatsApp.");
    }

    /// <summary>Gives the background sender time to act, for tests that expect nothing to be sent.</summary>
    public static Task SettleAsync() => Task.Delay(300);
}
