using System.Net;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Application.Features.Notifications.Phones;
using WeCan.Domain.Features.Notifications;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RegisterPhone: one row for each installation, which belongs to one account at a time.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RegisterPhoneTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        var phone = await PhoneAsync(asha.Client, "asha-1");

        // The push service gave the same installation another name, and the person changed the language.
        await DoneAsync(PhonesApi.RegisterAsync(asha.Client, phone, "asha-2", "ne"));
        Assert.Equal(1, await people.PhonesOfAsync(asha.Id));
        Assert.Equal("asha-2 2", await people.Api.Registration.ScalarAsync<string>(
            "SELECT registration_id || ' ' || language FROM wecan.push_devices WHERE installation_id = $1", phone));

        // The app was installed again on the same phone.
        await PhoneAsync(asha.Client, "asha-2");
        Assert.Equal(1, await people.PhonesOfAsync(asha.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => PhonesApi.RegisterAsync(client, Guid.NewGuid(), "phone"));

        using var asha = await people.HiddenAsync();
        foreach (var (installation, registration, language, field) in new (Guid, string?, string?, string)[]
        {
            (Guid.Empty, "phone", "en", "installationId"),
            (Guid.NewGuid(), null, "en", "registrationId"),
            (Guid.NewGuid(), "", "en", "registrationId"),
            (Guid.NewGuid(), "two words", "en", "registrationId"),
            (Guid.NewGuid(), "phone\n", "en", "registrationId"),
            (Guid.NewGuid(), new string('a', 513), "en", "registrationId"),
            (Guid.NewGuid(), "phone", null, "language"),
            (Guid.NewGuid(), "phone", "fr", "language")
        })
        {
            using var refused = await PhonesApi.RegisterAsync(asha.Client, installation, registration, language);
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        Assert.Equal(0, await people.PhonesOfAsync(asha.Id));
        await DoneAsync(PhonesApi.RegisterAsync(asha.Client, Guid.NewGuid(), new string('a', 512)));
    }

    [Fact]
    public async Task APhoneBelongsToWhoeverUsedItLastAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        var phone = await PhoneAsync(asha.Client, "shared-phone");
        await DoneAsync(PhonesApi.RegisterAsync(bikash.Client, phone, "shared-phone"));
        Assert.Equal(0, await people.PhonesOfAsync(asha.Id));
        Assert.Equal(1, await people.PhonesOfAsync(bikash.Id));
    }

    [Fact]
    public async Task OnePhoneAtOnceInTwoAccountsStaysWithOneAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        await Task.WhenAll(Enumerable.Range(0, 12).Select(turn => DoneAsync(PhonesApi.RegisterAsync(
            turn % 2 == 0 ? asha.Client : bikash.Client, Guid.NewGuid(), "contested-phone"))));
        Assert.Equal(1, await people.PhonesOfAsync(asha.Id) + await people.PhonesOfAsync(bikash.Id));
    }

    [Fact]
    public async Task OldPhonesAreForgottenAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        var first = await PhoneAsync(asha.Client, "many-0");
        for (var number = 1; number <= AlertRules.MostPhones; number++)
        {
            people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
            await PhoneAsync(asha.Client, $"many-{number}");
        }

        Assert.Equal(AlertRules.MostPhones, await people.PhonesOfAsync(asha.Id));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.push_devices WHERE installation_id = $1", first));

        people.Api.Registration.Clock.Advance(AlertRules.PhoneKeptFor + TimeSpan.FromMinutes(1));
        await using var scope = people.Api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetServices<IDiscoveryCleanup>()
            .Single(cleanup => cleanup is PhoneCleanup).RunAsync(CancellationToken.None);
        Assert.Equal(0, await people.PhonesOfAsync(asha.Id));
    }
}
