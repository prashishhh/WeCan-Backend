using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>WithdrawApplication: the applicant changes their mind.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class WithdrawApplicationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        for (var time = 1; time <= OpportunityRules.ApplicationsPerListing; time++)
        {
            var application = await AppliedAsync(bikash.Client, id, $"Attempt {time}");
            Assert.Contains($"Attempt {time}", (await ItemsAsync(ApplicationsAsync(asha.Client, id))).ToJsonString());
            Assert.Contains("application_received", await ToldAsync(people, asha.Client, id));
            await DoneAsync(AnswerAsync(bikash.Client, id, application, "withdraw"));
            await DoneAsync(AnswerAsync(bikash.Client, id, application, "withdraw"));
            Assert.Empty(await ReceivedAsync(asha.Client, id));
            Assert.Empty(await ToldAsync(people, asha.Client, id));
        }

        await ConflictAsync(ApplyAsync(bikash.Client, id), "already_applied");
    }

    [Fact]
    public async Task AClosedListingLetsAnApplicantGoAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await DoneAsync(AnswerAsync(bikash.Client, id, application, "withdraw"));
        await ConflictAsync(AnswerAsync(asha.Client, id, application, "accept"), "application_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => AnswerAsync(client, Guid.NewGuid(), Guid.NewGuid(), "withdraw"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        await AppliedAsync(chandra.Client, id);
        await NotFoundAsync(AnswerAsync(chandra.Client, id, application, "withdraw"));
        await NotFoundAsync(AnswerAsync(asha.Client, id, application, "withdraw"));
        await AcceptedAsync(asha.Client, id, application);
        await ConflictAsync(AnswerAsync(bikash.Client, id, application, "withdraw"), "application_closed");
    }
}
