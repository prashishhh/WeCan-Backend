using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>StartNowSession: one session per person, with checked choices, for a finished and visible profile.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class StartNowSessionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-humla-namkha");
        using var bikash = await NowApi.PersonAsync(people, "np-humla-namkha");
        using var response = await StartAsync(asha.Client, Choices(("minutes", 90),
            ("intents", new JsonArray("socializing", "friendship")), ("category", "coffee-and-tea"),
            ("note", "  Coffee near the lake?  ")));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var started = await RegistrationApi.ReadObjectAsync(response);
        var endsAt = people.Api.Registration.Clock.GetUtcNow().AddMinutes(90);
        Assert.Equal(endsAt, started["endsAt"]!.GetValue<DateTimeOffset>());

        var card = Assert.Single(await ItemsAsync(NowApi.BrowseAsync(bikash.Client)))!;
        Assert.Equal(asha.Id, card["person"]!["userId"]!.GetValue<Guid>());
        Assert.NotNull(card["person"]!["photo"]!["small"]);
        Assert.False(card["invited"]!.GetValue<bool>());
        var details = card["details"]!;
        Assert.Equal(["socializing", "friendship"], Strings(details["intents"]));
        Assert.Equal("Coffee and tea", details["category"]!["name"]!.GetValue<string>());
        Assert.Equal("Coffee near the lake?", details["note"]!.GetValue<string>());
        Assert.Equal("np-humla-namkha", details["area"]!["code"]!.GetValue<string>());
        Assert.Equal("nearby", details["audience"]!.GetValue<string>());
        Assert.Equal(90, details["minutes"]!.GetValue<int>());

        // Another area may be named, for somebody who is out of town.
        using var chandra = await NowApi.PersonAsync(people, "np-humla-simkot");
        await StartedAsync(chandra.Client, ("areaCode", "np-humla-namkha"));
        Assert.Equal(2, (await SeenAsync(bikash.Client)).Length);
    }

    [Fact]
    public async Task TwoPhonesStartOneSessionAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        for (var round = 0; round < 3; round++)
        {
            var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => StartAsync(asha.Client)));
            var started = Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
            var id = (await RegistrationApi.ReadObjectAsync(started))["sessionId"]!.GetValue<Guid>();
            foreach (var refused in answers.Where(answer => answer != started))
            {
                var problem = await AssertProblemAsync(refused, HttpStatusCode.Conflict, "now_already_active");
                Assert.Equal(id, problem["sessionId"]!.GetValue<Guid>());
            }

            Array.ForEach(answers, answer => answer.Dispose());
            await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        }
    }

    [Fact]
    public async Task AFinishedSessionDoesNotStandInTheWayAlthoughTheJobIsLateAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        var first = await StartedAsync(asha.Client, ("minutes", 30));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(30));
        using var later = await people.AgainAsync(asha);
        var second = await StartedAsync(later.Client);
        Assert.Equal((short)NowStatus.Expired, await SessionStatusAsync(people, first));
        Assert.Equal((short)NowStatus.Active, await SessionStatusAsync(people, second));
    }

    [Fact]
    public async Task ANoteCanBeReportedAndRemovedAsync()
    {
        await using var people = NowApi.People();
        using var asha = await NowApi.PersonAsync(people, "np-humla-adanchuli");
        using var bikash = await NowApi.PersonAsync(people, "np-humla-adanchuli");
        var session = await StartedAsync(asha.Client, ("note", "Bring money"));
        using var own = await SafetyApi.ReportAsync(asha.Client, session, "scam", targetType: "now_session");
        await AssertProblemAsync(own, HttpStatusCode.NotFound, "not_found");

        var report = await ModerationApi.ReportedAsync(bikash.Client, session, "scam", "now_session");
        Assert.Equal("Bring money", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy->>'note' FROM wecan.reports WHERE case_id = $1", report));
        await StaffApi.OwnerAsync("SELECT wecan.remove_reported_content(5::smallint, $1, now())", session);
        Assert.Null((await OwnAsync(asha.Client))!["details"]!["note"]);

        // The notes of an invitation follow the same way, for its receiver only.
        var invitation = await InvitedAsync(bikash.Client, session, "I bring some");
        using var sender = await SafetyApi.ReportAsync(bikash.Client, invitation, "scam",
            targetType: "now_invitation");
        await AssertProblemAsync(sender, HttpStatusCode.NotFound, "not_found");
        await ModerationApi.ReportedAsync(asha.Client, invitation, "scam", "now_invitation");
        await StaffApi.OwnerAsync("SELECT wecan.remove_reported_content(6::smallint, $1, now())", invitation);
        Assert.Null(Assert.Single(await ItemsAsync(NowApi.ListAsync(asha.Client)))!["note"]);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = NowApi.People();
        await AssertClosedAsync(people.Api, client => StartAsync(client), ChatApi.ChatScope);

        using var asha = await people.HiddenAsync();
        using var unfinished = await StartAsync(asha.Client);
        Assert.Equal(["intents", "interests", "area", "bio", "photo"],
            Strings((await AssertProblemAsync(unfinished, HttpStatusCode.Conflict, "profile_incomplete"))["missing"]));
        await PhotosApi.ApprovedAsync(asha.Id);
        await PeopleApi.ChangeAsync(asha);
        await RefusedAsync(StartAsync(asha.Client), HttpStatusCode.Conflict, "profile_hidden");

        foreach (var (field, value) in new (string, JsonNode?)[]
                 {
                     ("minutes", 45), ("minutes", 0), ("intents", new JsonArray()), ("intents", new JsonArray("dating")),
                     ("intents", new JsonArray("study", "study")), ("category", "Coffee"), ("category", "made-up"),
                     ("note", new string('a', NowNote.MaxLength + 1)), ("areaCode", "np-kaski"),
                     ("areaCode", "Pokhara"), ("audience", "everyone")
                 })
        {
            using var bikash = await people.VisibleAsync();
            using var refused = await StartAsync(bikash.Client, Choices((field, value)));
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        using var chandra = await people.VisibleAsync();
        await RefusedAsync(StartAsync(chandra.Client, Choices(("note", "Call me on 9841234567"))),
            HttpStatusCode.BadRequest, "contact_details_not_allowed");
        await RefusedAsync(StartAsync(chandra.Client, Choices(("note", "Coffee, muji?"))), HttpStatusCode.BadRequest,
            "text_not_allowed");
        Assert.Null(await OwnAsync(chandra.Client));

        people.Switches.On.Remove(DiscoveryFeature.Now);
        await RefusedAsync(StartAsync(chandra.Client), HttpStatusCode.NotFound, "not_found");
    }
}
