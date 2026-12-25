using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemovePhone: only the caller's own, and always possible.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemovePhoneTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        var phone = await PhoneAsync(asha.Client, "asha-phone");
        await PhoneAsync(asha.Client, "asha-tablet");
        await DoneAsync(PhonesApi.RemoveAsync(asha.Client, phone));
        await DoneAsync(PhonesApi.RemoveAsync(asha.Client, phone));
        Assert.Equal(1, await people.PhonesOfAsync(asha.Id));

        // Saying goodbye works for an account that may not use Discovery any more.
        await people.Api.Registration.ExecuteAsync(
            "UPDATE wecan.user_profiles SET date_of_birth = NULL WHERE user_id = $1", asha.Id);
        await DoneAsync(PhonesApi.RemoveAsync(asha.Client, phone));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var anonymous = people.Api.Registration.Host.CreateClient();
        using var unauthenticated = await PhonesApi.RemoveAsync(anonymous, Guid.NewGuid());
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);
        var (reader, _, _) = await DiscoveryProfileApi.SignedInAsync(people.Api, "profile:read offline_access");
        using (reader)
        {
            using var unscoped = await PhonesApi.RemoveAsync(reader, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
        }

        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        var phone = await PhoneAsync(asha.Client, "asha-phone");
        await DoneAsync(PhonesApi.RemoveAsync(bikash.Client, phone));
        Assert.Equal(1, await people.PhonesOfAsync(asha.Id));
    }
}
