using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetAccountNotice: a person reads their own notices, until their account is deleted.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetAccountNoticeTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        await DecidedAsync(staff.Client, Account(bikash.Id, "/warnings"), Decision("impersonation"));
        using var response = await GetAsync(bikash.Client, $"{Notices}/{await NoticeAsync(bikash.Id)}");
        var notice = await OkAsync(response);
        Assert.Equal("warning", notice["type"]!.GetValue<string>());
        Assert.Equal("impersonation", notice["rule"]!.GetValue<string>());
        Assert.Null(notice["removedType"]);
        Assert.DoesNotContain(Why, notice.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        await DecidedAsync(staff.Client, Account(bikash.Id, "/warnings"), Decision());
        var id = await NoticeAsync(bikash.Id);
        await AssertClosedAsync(people.Api, client => GetAsync(client, $"{Notices}/{id}"));
        using var other = await GetAsync(asha.Client, $"{Notices}/{id}");
        await AssertProblemAsync(other, HttpStatusCode.NotFound, "not_found");
    }

    private static Task<Guid> NoticeAsync(Guid userId) =>
        OwnerScalarAsync<Guid>("SELECT id FROM wecan.account_notices WHERE user_id = $1", userId);
}
