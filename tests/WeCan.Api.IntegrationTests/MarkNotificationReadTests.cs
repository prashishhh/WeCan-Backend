using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>MarkNotificationRead: only the caller's own.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class MarkNotificationReadTests
{
    private static Task<HttpResponseMessage> ReadAsync(HttpClient client, Guid id) =>
        client.PutAsync(new Uri($"{Notifications}/{id}/read", UriKind.Relative), content: null);

    private static async Task<Guid> OnlyAsync(HttpClient client) =>
        Assert.Single(await ItemsAsync(NotificationsAsync(client)))!["notificationId"]!.GetValue<Guid>();

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SentAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        var id = await OnlyAsync(bikash.Client);
        await DoneAsync(ReadAsync(bikash.Client, id));
        await DoneAsync(ReadAsync(bikash.Client, id));
        using var response = await NotificationsAsync(bikash.Client);
        var list = await AccountNamesApi.OkAsync(response);
        Assert.Equal(0, list["unreadCount"]!.GetValue<int>());
        Assert.True(list["items"]![0]!["read"]!.GetValue<bool>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => ReadAsync(client, Guid.NewGuid()));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SentAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        using var foreign = await ReadAsync(asha.Client, await OnlyAsync(bikash.Client));
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        using var response = await NotificationsAsync(bikash.Client);
        Assert.Equal(1, (await AccountNamesApi.OkAsync(response))["unreadCount"]!.GetValue<int>());
    }
}
