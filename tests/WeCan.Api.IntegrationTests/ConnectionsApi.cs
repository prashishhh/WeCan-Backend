using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Notifications.DispatchEvents;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that send, answer and list requests, with People switched on and photos approved.</summary>
internal sealed class ConnectionsApi : IAsyncDisposable
{
    public const string Requests = "/api/v1/connections/requests";
    public const string Connections = "/api/v1/connections";
    public const string Notifications = "/api/v1/notifications";

    private readonly string scope;

    /// <param name="scope">What every person signs in for.</param>
    /// <param name="more">Further stand-ins of a test.</param>
    public ConnectionsApi(string scope = DiscoveryProfileApi.Scope, Action<IServiceCollection>? more = null)
    {
        this.scope = scope;
        Api = new SignInApi(services: services =>
        {
            services.AddSingleton<IFeatureSwitches>(Switches);
            more?.Invoke(services);
        });
    }

    public SignInApi Api { get; }

    public Switchboard Switches { get; } = new(DiscoveryFeature.People);

    public ValueTask DisposeAsync() => Api.DisposeAsync();

    /// <summary>One signed-in person.</summary>
    internal sealed record Member(HttpClient Client, string Email, Guid Id) : IDisposable
    {
        public void Dispose() => Client.Dispose();
    }

    /// <summary>A person who appears in People.</summary>
    public async Task<Member> VisibleAsync()
    {
        var member = await HiddenAsync();
        await DiscoveryProfileApi.AppearAsync(member.Client);
        return member;
    }

    /// <summary>A person who may use Discovery and did not set up a profile.</summary>
    public async Task<Member> HiddenAsync()
    {
        var (client, email, id) = await DiscoveryProfileApi.SignedInAsync(Api, scope);
        return new Member(client, email, id);
    }

    /// <summary>The same person signed in again, after the clock moved past the life of a token.</summary>
    public async Task<Member> AgainAsync(Member member) =>
        member with { Client = await AccountNamesApi.ClientAsync(Api, member.Email, scope) };

    public static Task<HttpResponseMessage> SendAsync(HttpClient client, Guid otherId, string? introduction = null)
    {
        var body = new JsonObject { ["userId"] = otherId };
        if (introduction is not null)
        {
            body["introduction"] = introduction;
        }

        return client.PostAsJsonAsync(new Uri(Requests, UriKind.Relative), body);
    }

    /// <summary>Sends a request that is accepted for delivery, and returns its identifier.</summary>
    public static async Task<Guid> SentAsync(HttpClient client, Guid otherId, string? introduction = null)
    {
        using var response = await SendAsync(client, otherId, introduction);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await RegistrationApi.ReadObjectAsync(response))["requestId"]!.GetValue<Guid>();
    }

    /// <summary>Accepts, declines or cancels a request.</summary>
    public static Task<HttpResponseMessage> CloseAsync(HttpClient client, Guid requestId, string action) =>
        client.PostAsync(new Uri($"{Requests}/{requestId}/{action}", UriKind.Relative), content: null);

    public static async Task ClosedAsync(HttpClient client, Guid requestId, string action)
    {
        using var response = await CloseAsync(client, requestId, action);
        Assert.True(response.IsSuccessStatusCode, $"{action} answered {response.StatusCode}.");
    }

    /// <summary>Connects two visible people.</summary>
    public static async Task<Guid> ConnectAsync(Member one, Member other)
    {
        var id = await SentAsync(one.Client, other.Id);
        await ClosedAsync(other.Client, id, "accept");
        return id;
    }

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, Guid connectionId) =>
        client.DeleteAsync(new Uri($"{Connections}/{connectionId}", UriKind.Relative));

    public static Task<HttpResponseMessage> RequestsAsync(HttpClient client, string query = "?direction=received") =>
        client.GetAsync(new Uri(Requests + query, UriKind.Relative));

    public static Task<HttpResponseMessage> ListAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Connections + query, UriKind.Relative));

    public static Task<HttpResponseMessage> NotificationsAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Notifications + query, UriKind.Relative));

    /// <summary>The items of a list that answered 200.</summary>
    public static async Task<JsonArray> ItemsAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        return (await AccountNamesApi.OkAsync(response))["items"]!.AsArray();
    }

    /// <summary>Asserts that a call is refused with this status and code.</summary>
    public static async Task RefusedAsync(Task<HttpResponseMessage> call, HttpStatusCode status, string code)
    {
        using var response = await call;
        await DiscoveryProfileApi.AssertProblemAsync(response, status, code);
    }

    /// <summary>Turns the waiting events into notifications, as the background service does.</summary>
    public async Task DispatchAsync()
    {
        await using var scope = Api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DispatchEventsHandler>().HandleAsync(CancellationToken.None);
    }

    /// <summary>Tidies requests, as the background service does.</summary>
    public async Task<int> CleanUpAsync()
    {
        await using var scope = Api.Registration.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IConnections>()
            .CleanUpAsync(Api.Registration.Clock.GetUtcNow(), CancellationToken.None);
    }

    /// <summary>The stored status of a request or connection.</summary>
    public Task<short> StatusAsync(Guid id) =>
        Api.Registration.ScalarAsync<short>("SELECT status FROM wecan.connections WHERE id = $1", id);
}
