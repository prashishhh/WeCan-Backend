using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AddBannedWord: a new word is refused in the next text within a minute.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AddBannedWordTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        var word = NewWord();
        using (var allowed = await SaveAsync(bikash.Client, Answers(("bio", $"I like {word}."))))
        {
            await OkAsync(allowed);
        }

        await DecidedAsync(staff.Client, BannedWords, Entry($"  {word.ToUpperInvariant()} "));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        using (var refused = await SaveAsync(bikash.Client, Answers(("bio", $"I like {word}."))))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        Assert.Equal(1, await OwnerScalarAsync<long>("""
            SELECT count(*) FROM wecan.staff_actions WHERE kind = 12 AND word = $1 AND staff_id = $2 AND reason = $3
            """, word, staff.Id, Why));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var word = NewWord();
        await AssertStaffOnlyAsync(api, client => PostAsync(client, BannedWords, Entry(word)));
        using var staff = await StaffAsync(api);
        await RefusedAsync(staff.Client, BannedWords, Entry(word, "hi"), HttpStatusCode.BadRequest, "invalid_input",
            "language");
        foreach (var bad in new[] { "", "a", "?!", new string('a', 61) })
        {
            await RefusedAsync(staff.Client, BannedWords, Entry(bad), HttpStatusCode.BadRequest, "invalid_input",
                "word");
        }

        await RefusedAsync(staff.Client, BannedWords, Entry(word, reason: ""), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        await DecidedAsync(staff.Client, BannedWords, Entry(word));
        await RefusedAsync(staff.Client, BannedWords, Entry(word), HttpStatusCode.Conflict, "already_listed");
    }

    /// <summary>A word that no other test uses, in letters only, because many digits look like a phone number.</summary>
    internal static string NewWord() =>
        string.Concat(Guid.NewGuid().ToString("N").Select(digit => (char)('g' + Convert.ToInt32(digit.ToString(), 16))));

    internal static JsonObject Entry(string word, string language = "en", string reason = Why) => new()
    {
        ["word"] = word,
        ["language"] = language,
        ["reason"] = reason
    };
}
