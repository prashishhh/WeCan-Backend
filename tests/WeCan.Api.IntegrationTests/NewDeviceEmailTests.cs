using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.SignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The new-device email sent when a device signs in (login step 2E).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class NewDeviceEmailTests
{
    private const string IPhone = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15";

    [Fact]
    public async Task EachNewSessionIsAnnouncedToTheAccountAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        using var browser = api.Browser();
        browser.DefaultRequestHeaders.UserAgent.ParseAdd(IPhone);

        await TokensAsync(browser, email);

        var notice = Assert.Single(api.Registration.Sender.NewDevices);
        Assert.Equal(email, notice.Email, StringComparer.OrdinalIgnoreCase);
        Assert.Equal("iPhone", notice.Device);
        Assert.Equal(api.Registration.Clock.GetUtcNow(), notice.At);
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.new_device_notified'",
            userId));
    }

    [Fact]
    public async Task FailedDeliveryOrRefusedSignInSendsOrRecordsNothingAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();

        // The provider refuses the notice: the sign-in still completes, and no notice is recorded as sent.
        api.Registration.Sender.Available = false;
        using var browser = api.Browser();
        await TokensAsync(browser, email);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE user_id = $1 AND event_type = 'session.new_device_notified'",
            userId));

        // A wrong password starts no session, so nothing is sent.
        api.Registration.Sender.Available = true;
        var before = api.Registration.Sender.NewDevices.Count;
        using var other = api.Browser();
        using var wrong = await SignInAsync(other, email, "Wrong-password-123!");
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);
        Assert.Equal(before, api.Registration.Sender.NewDevices.Count);
    }
}
