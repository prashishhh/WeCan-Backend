using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListBannedWords: staff see the whole list.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListBannedWordsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);
        using var response = await GetAsync(staff.Client, BannedWords);
        var words = (await OkAsync(response))["items"]!.AsArray();
        Assert.Contains(words, word => word!["word"]!.GetValue<string>() == "call girl"
            && word["language"]!.GetValue<string>() == "en");
        Assert.Contains(words, word => word!["language"]!.GetValue<string>() == "ne");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertStaffOnlyAsync(api, client => GetAsync(client, BannedWords));
    }
}
