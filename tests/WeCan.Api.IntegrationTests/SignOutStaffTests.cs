using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SignOutStaff: the bearer stops working at once, and only that one.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SignOutStaffTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        using var second = Browser(api);
        await SignInAgainAsync(api, second, member.Email, member.Secret);
        using (var ended = await member.Client.DeleteAsync(new Uri(CurrentSession, UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.NoContent, ended.StatusCode);
        }

        using var after = await GetAsync(member.Client, CurrentSession);
        await AssertProblemAsync(after, HttpStatusCode.Unauthorized, "unauthenticated");
        using var other = await GetAsync(second, CurrentSession);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertStaffOnlyAsync(api, client => client.DeleteAsync(new Uri(CurrentSession, UriKind.Relative)));
    }
}
