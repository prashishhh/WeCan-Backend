using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Media;
using Xunit;
using static WeCan.Api.IntegrationTests.CoversApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SetEventCover: the picture waits for staff, and others see the approved one until then.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SetEventCoverTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await ModerationApi.EmptyQueueAsync();
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await EventsApi.PublishedAsync(people, asha.Client);
        Assert.Empty(Covers(await EventsApi.OpenedAsync(asha.Client, id)));

        var first = await SentAsync(asha.Client, EventCover(id));
        Assert.Equal(["waiting"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));
        Assert.Empty(Covers(await EventsApi.OpenedAsync(bikash.Client, id)));

        // Staff find it among the photos and see what it belongs to, without photos to compare a face with.
        using (var queue = await GetAsync(staff.Client, ModerationApi.Queue))
        {
            var item = Assert.Single((await AccountNamesApi.OkAsync(queue))["items"]!.AsArray())!;
            Assert.Equal("photo", item["type"]!.GetValue<string>());
            Assert.Equal(first, item["itemId"]!.GetValue<Guid>());
        }

        using (var opened = await GetAsync(staff.Client, $"{PhotosApi.Checks}/{first}"))
        {
            var check = await AccountNamesApi.OkAsync(opened);
            Assert.Equal("event_cover", check["purpose"]!.GetValue<string>());
            Assert.Equal(id, check["cover"]!["id"]!.GetValue<Guid>());
            Assert.Equal("Lake clean-up", check["cover"]!["title"]!.GetValue<string>());
            Assert.Empty(check["others"]!.AsArray());
        }

        await DoneAsync(SavedItemsApi.SaveAsync(bikash.Client, "event", id));
        Assert.Null(await SavedCoverAsync(bikash.Client));
        await ApproveAsync(staff, first);
        Assert.Equal(["shown"], Covers(await EventsApi.OpenedAsync(bikash.Client, id)));
        Assert.NotNull(await SavedCoverAsync(bikash.Client));
        Assert.Contains("event_cover_approved", await EventsApi.ToldAsync(people, asha.Client, id));

        // The approved one stays until the next is approved, and only the newest waits.
        var shown = Address(await EventsApi.OpenedAsync(bikash.Client, id));
        var second = await SentAsync(asha.Client, EventCover(id));
        var third = await SentAsync(asha.Client, EventCover(id));
        Assert.Equal("4 0", await PhotosApi.StoredAsync(second));
        Assert.Equal(["shown", "waiting"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));
        Assert.Equal(shown, Address(await EventsApi.OpenedAsync(bikash.Client, id)));
        await ApproveAsync(staff, third);
        Assert.Equal(["shown"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));
        Assert.NotEqual(shown, Address(await EventsApi.OpenedAsync(bikash.Client, id)));
        Assert.Equal("4 0", await PhotosApi.StoredAsync(first));

        // The files of those that are gone go too.
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Single(people.Api.Photos.Files);
    }

    [Fact]
    public async Task ARefusedCoverSaysWhyUntilTheNextOneAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await EventsApi.DraftedAsync(people, asha.Client);
        var cover = await SentAsync(asha.Client, EventCover(id));

        // A cover does not have to show anybody.
        await ModerationApi.RefusedAsync(staff.Client, $"{PhotosApi.Checks}/{cover}/refusal",
            new JsonObject { ["refusal"] = "not_yourself" }, HttpStatusCode.BadRequest, "invalid_input", "refusal");
        await RefuseAsync(staff, cover, "contact_details");
        Assert.Equal(["refused contact_details"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));
        Assert.Equal(["event_cover_refused"], await EventsApi.ToldAsync(people, asha.Client, id));
        await SentAsync(asha.Client, EventCover(id));
        Assert.Equal(["waiting"], Covers(await EventsApi.OpenedAsync(asha.Client, id)));
    }

    [Fact]
    public async Task ACoverIsNoProfilePhotoAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        var id = await OwnedAsync(people, asha);
        var cover = await SentAsync(asha.Client, EventCover(id));
        // Staff say by mistake that it shows a face. It still cannot stand for the person.
        await ModerationApi.DecidedAsync(staff.Client, $"{PhotosApi.Checks}/{cover}/approval",
            new JsonObject { ["showsFace"] = true });
        Assert.Empty(await PhotosApi.ListAsync(asha.Client));
        using var saved = await SaveAsync(asha.Client, Answers());
        Assert.Equal(["photo"], Strings((await AccountNamesApi.OkAsync(saved))["missing"]));
        using var gone = await PhotosApi.TakeAwayAsync(asha.Client, cover);
        await AssertProblemAsync(gone, HttpStatusCode.NotFound, "not_found");
        Assert.Equal("2 0", await PhotosApi.StoredAsync(cover));
    }

    [Fact]
    public async Task TwoAtOnceLeaveOneWaitingAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        var id = await EventsApi.DraftedAsync(people, asha.Client);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SetAsync(asha.Client, EventCover(id))));
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal(1, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.media_files WHERE subject_id = $1 AND state <> 4", id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await EventsApi.AssertGuardedAsync(people, client => SetAsync(client, EventCover(Guid.NewGuid())));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await EventsApi.PublishedAsync(people, asha.Client);
        await DoneAsync(EventsApi.RegisterAsync(bikash.Client, id));
        await EventsApi.NotFoundAsync(SetAsync(bikash.Client, EventCover(id)));
        await EventsApi.NotFoundAsync(SetAsync(asha.Client, EventCover(Guid.NewGuid())));

        foreach (var (file, status, code) in new[]
        {
            ("<svg/>"u8.ToArray(), HttpStatusCode.BadRequest, "photo_not_readable"),
            (PhotosApi.Picture(800, 399), HttpStatusCode.BadRequest, "photo_too_small"),
            (new byte[(10 * 1024 * 1024) + 1], HttpStatusCode.RequestEntityTooLarge, "photo_too_large")
        })
        {
            using var refused = await SetAsync(asha.Client, EventCover(id), file);
            await AssertProblemAsync(refused, status, code);
        }

        using (var form = new MultipartFormDataContent { { new StringContent("x"), "other" } })
        using (var nothing = await asha.Client.PutAsync(new Uri(EventCover(id), UriKind.Relative), form))
        {
            await AssertProblemAsync(nothing, HttpStatusCode.BadRequest, "photo_not_readable");
        }

        people.Api.Photos.Works = false;
        using (var broken = await SetAsync(asha.Client, EventCover(id)))
        {
            await AssertProblemAsync(broken, HttpStatusCode.ServiceUnavailable, "photos_unavailable");
        }

        people.Api.Photos.Works = true;
        await SentAsync(asha.Client, EventCover(id));
        // What is over keeps no picture for staff to check, and takes no new one.
        await DoneAsync(EventsApi.ActAsync(asha.Client, id, "cancel"));
        Assert.Empty(Covers(await EventsApi.OpenedAsync(asha.Client, id)));
        await EventsApi.ConflictAsync(SetAsync(asha.Client, EventCover(id)), "event_closed");

        // Covers and profile photos share the limit of the day: five of ten are used.
        for (var i = 5; i < PhotoRules.UploadsPerWindow; i++)
        {
            using var bad = await PhotosApi.UploadAsync(asha.Client, [1, 2, 3]);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        var other = await EventsApi.DraftedAsync(people, asha.Client);
        await ConnectionsApi.RefusedAsync(SetAsync(asha.Client, EventCover(other)), HttpStatusCode.TooManyRequests,
            "rate_limited");
    }

    // A draft whose organizer has no photo of their own yet.
    private static async Task<Guid> OwnedAsync(ConnectionsApi people, ConnectionsApi.Member person)
    {
        using var other = await people.VisibleAsync();
        var id = await EventsApi.DraftedAsync(people, other.Client);
        await OwnerAsync("UPDATE wecan.events SET organizer_id = $2 WHERE id = $1", id, person.Id);
        return id;
    }
}
