using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Safety;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ReportContent: a report with a copy of the text, which hiding, blocking or editing cannot avoid.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ReportContentTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (asha, _, ashaId) = await DiscoveryProfileApi.SignedInAsync(api);
        var (bikash, _, bikashId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            await AppearAsync(bikash);
            using var sent = await ReportAsync(asha, bikashId, "scam", " Asked for money.\r\nTwice. ");
            var id = await ReportIdAsync(sent);

            // A second report while the first is open is the same report.
            using var again = await ReportAsync(asha, bikashId, "harassment");
            Assert.Equal(id, await ReportIdAsync(again));

            // The copy keeps the text as it was.
            using var edited = await SaveAsync(bikash, Answers(("bio", "Something else entirely now.")));
            await OkAsync(edited);
            Assert.Equal(1, await api.Registration.CountAsync("""
                SELECT count(*) FROM wecan.reports
                WHERE id = $1 AND reporter_id = $2 AND subject_id = $3 AND target_id = $3 AND target_type = 1
                  AND reason = 3 AND note = E'Asked for money.\nTwice.' AND status = 1
                """, id, ashaId, bikashId));
            var copy = JsonNode.Parse(await api.Registration.ScalarAsync<string>(
                "SELECT content_copy::text FROM wecan.reports WHERE id = $1", id))!;
            Assert.Equal(Bio, copy["bio"]!.GetValue<string>());
            Assert.Equal(await CurrentUsernameAsync(api.Registration, bikashId), copy["username"]!.GetValue<string>());
            Assert.Equal((await PhotosApi.ListAsync(bikash)).Count, copy["photos"]!.AsArray().Count);
            Assert.Equal(4, copy.AsObject().Count);
        }
    }

    [Fact]
    public async Task HidingBlockingAndLeavingDoNotAvoidAReportAsync()
    {
        await using var api = new SignInApi();
        var (bikash, _, bikashId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (bikash)
        {
            // Hidden, blocked by the person, and suspended all give the same answer.
            foreach (var step in new[] { 1, 2, 3 })
            {
                var (reporter, _, reporterId) = await DiscoveryProfileApi.SignedInAsync(api);
                using (reporter)
                {
                    if (step >= 2)
                    {
                        await DoneAsync(BlockAsync(bikash, reporterId));
                    }

                    if (step == 3)
                    {
                        await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", bikashId);
                    }

                    using var sent = await ReportAsync(reporter, bikashId);
                    await ReportIdAsync(sent);
                }
            }
        }
    }

    [Fact]
    public async Task TheDailyLimitHoldsForReportsSentAtOnceAsync()
    {
        await using var api = new SignInApi();
        var targets = new List<Guid>();
        for (var i = 0; i <= ReportRules.PerWindow; i++)
        {
            targets.Add((await api.RegisterAsync()).UserId);
        }

        var (client, email, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            var answers = await Task.WhenAll(targets.Select(target => ReportAsync(client, target)));
            Assert.Equal(ReportRules.PerWindow, answers.Count(answer => answer.StatusCode == HttpStatusCode.Accepted));
            var limited = Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.TooManyRequests);
            await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
            Assert.Equal(ReportRules.Window, limited.Headers.RetryAfter!.Delta);
            Array.ForEach(answers, answer => answer.Dispose());
            Assert.Equal(ReportRules.PerWindow, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.reports WHERE reporter_id = $1", userId));
        }

        // A day later the person can report again. The sign-in is new, because the old token expired.
        api.Registration.Clock.Advance(ReportRules.Window);
        using var next = await ClientAsync(api, email, DiscoveryProfileApi.Scope);
        using var accepted = await ReportAsync(next, (await api.RegisterAsync()).UserId);
        await ReportIdAsync(accepted);
    }

    [Fact]
    public async Task TheSameReportSentTwiceAtOnceIsOneReportAsync()
    {
        await using var api = new SignInApi();
        var (_, target) = await api.RegisterAsync();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            var answers = await Task.WhenAll(ReportAsync(client, target), ReportAsync(client, target),
                ReportAsync(client, target));
            var ids = new HashSet<Guid>();
            foreach (var answer in answers)
            {
                ids.Add(await ReportIdAsync(answer));
                answer.Dispose();
            }

            Assert.Single(ids);
        }
    }

    [Fact]
    public async Task OnlyTheRecipientOfARequestCanReportItsIntroductionAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var request = await ConnectionsApi.SentAsync(asha.Client, bikash.Id, "Send me money first");
        // Declining and blocking do not prevent the report.
        await ConnectionsApi.ClosedAsync(bikash.Client, request, "decline");
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        using var reported = await ReportAsync(bikash.Client, request, "scam", targetType: "connection_request");
        var id = await ReportIdAsync(reported);
        Assert.Equal(1, await people.Api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.reports
            WHERE id = $1 AND subject_id = $2 AND content_copy ->> 'introduction' = 'Send me money first'
            """, id, asha.Id));

        using var stranger = await people.HiddenAsync();
        foreach (var client in new[] { asha.Client, stranger.Client })
        {
            using var refused = await ReportAsync(client, request, targetType: "connection_request");
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (_, target) = await api.RegisterAsync();
        await AssertClosedAsync(api, client => ReportAsync(client, target));

        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            foreach (var (call, code) in new (Func<Task<HttpResponseMessage>>, string)[]
            {
                (() => ReportAsync(client, userId), "invalid_target"),
                (() => ReportAsync(client, target, targetType: "unknown"), "invalid_target"),
                (() => ReportAsync(client, target, "bored"), "invalid_reason"),
                (() => ReportAsync(client, target, "incorrect_place_data"), "invalid_reason"),
                (() => ReportAsync(client, target, note: new string('a', 501)), "invalid_note")
            })
            {
                using var refused = await call();
                await AssertProblemAsync(refused, HttpStatusCode.BadRequest, code);
            }

            using var unknown = await ReportAsync(client, Guid.NewGuid());
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "not_found");
            Assert.Equal(0, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.reports WHERE reporter_id = $1", userId));
        }
    }
}
