using System.Net;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Api.Features.Staff.CreateManager;
using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The server command that creates the first manager, and the cleanup of old staff sessions.</summary>
/// <remarks>The command runs on a database of its own, because it refuses as soon as another manager exists.</remarks>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateManagerTests
{
    [Fact]
    public async Task TheFirstManagerIsCreatedOnceAndCanComeBackAsync()
    {
        await using var api = new SignInApi();
        await using var first = api.Registration.Host.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:WeCanStaff", Environment.GetEnvironmentVariable("WECAN_TEST_FIRST_MANAGER")!));
        using var browser = TokenServerHost.Client(first);
        var (unknown, answer) = await RunAsync(first.Services, "boss@example.com", "Boss",
            "nobody_" + Guid.NewGuid().ToString("N")[..12], noAccount: null);
        Assert.Equal(1, unknown);
        Assert.Contains("No WeCan account", answer, StringComparison.Ordinal);
        var (code, output) = await RunAsync(first.Services, "boss@example.com", "Boss");
        Assert.Equal(0, code);
        var secret = await SetUpAsync(api, browser, Token(output));
        await SignInAgainAsync(api, browser, "boss@example.com", secret);

        // Nobody else becomes a manager through the server from now on.
        var (refused, message) = await RunAsync(first.Services, "other@example.com", "Other");
        Assert.Equal(1, refused);
        Assert.Contains("Another manager", message, StringComparison.Ordinal);
        Assert.DoesNotContain("#", message, StringComparison.Ordinal);

        // The same manager lost the phone: the old session ends, and a new link sets up sign-in again.
        var (reset, again) = await RunAsync(first.Services, "BOSS@example.com", "Boss");
        Assert.Equal(0, reset);
        using (var ended = await GetAsync(browser, CurrentSession))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, ended.StatusCode);
        }

        browser.DefaultRequestHeaders.Authorization = null;
        await SignInAgainAsync(api, browser, "boss@example.com", await SetUpAsync(api, browser, Token(again)));
    }

    [Theory]
    [InlineData(null, "Boss")]
    [InlineData("boss@example.com", null)]
    [InlineData("nobody", "Boss")]
    public async Task AnUnusableAddressOrNameIsRefusedAsync(string? email, string? name)
    {
        await using var api = new SignInApi();
        var (code, output) = await RunAsync(api.Registration.Host.Services, email, name);
        Assert.Equal(1, code);
        Assert.Contains("Usage", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "yes")]
    [InlineData("boss_own", "true")]
    public async Task TheManagersOwnAccountIsNeverLeftOpenAsync(string? username, string? noAccount)
    {
        await using var api = new SignInApi();
        var (code, output) = await RunAsync(api.Registration.Host.Services, "boss@example.com", "Boss", username,
            noAccount);
        Assert.Equal(1, code);
        Assert.Contains("own WeCan username", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCommandNeedsTheTokenServerAsync()
    {
        await using var host = ApiPolicyTests.CreateHost();
        var (code, output) = await RunAsync(host.Services, "boss@example.com", "Boss");
        Assert.Equal(1, code);
        Assert.Contains("TokenServer:Enabled", output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://staff.wecan.test")]
    [InlineData("https://staff.wecan.test/path")]
    [InlineData("https://staff.wecan.test/#x")]
    [InlineData("staff.wecan.test")]
    public void AnUnsafeDashboardAddressStopsStartup(string address)
    {
        using var host = TokenServerHost.Create(clientAddress: null, ("Staff:DashboardUrl", address));
        Assert.Throws<InvalidOperationException>(() => host.Services);
    }

    [Fact]
    public async Task OldSessionsAndInvitationsAreRemovedAndTheRecordStaysAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        api.Registration.Clock.Advance(StaffRules.SessionLifetime + StaffRules.EndedKeptFor - TimeSpan.FromMinutes(1));
        await CleanUpAsync(api);
        Assert.Equal(1, await SessionsAsync(member.Id));

        api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await CleanUpAsync(api);
        Assert.Equal(0, await SessionsAsync(member.Id));
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_invitations WHERE staff_id = $1", member.Id));
        Assert.Equal(2, (await ActionsAsync(member.Id)).Count);
    }

    private static Task<long> SessionsAsync(Guid staffId) =>
        OwnerScalarAsync<long>("SELECT count(*) FROM wecan.staff_sessions WHERE staff_id = $1", staffId);

    private static async Task CleanUpAsync(SignInApi api)
    {
        await using var scope = api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IDiscoveryCleanup>().Single(part => part.Name == "staff sessions")
            .RunAsync(CancellationToken.None);
    }

    private static async Task<(int Code, string Output)> RunAsync(IServiceProvider services, string? email, string? name,
        string? username = null, string? noAccount = "true")
    {
        await using var output = new StringWriter();
        var code = await CreateManagerCommand.RunAsync(services, email, name, username, noAccount, output, CancellationToken.None);
        return (code, output.ToString());
    }

    private static string Token(string output) => output.Trim().Split('#')[1];
}
