using WeCan.Application.Features.Communities.CreateCommunityPost;
using WeCan.Application.Features.Communities.CreateCommunityReply;
using WeCan.Application.Features.Communities.DeleteCommunityPost;
using WeCan.Application.Features.Communities.DeleteCommunityReply;
using WeCan.Application.Features.Communities.GetCommunityPost;
using WeCan.Application.Features.Communities.ListCommunityPosts;
using WeCan.Application.Features.Communities.ListCommunityReplies;
using WeCan.Application.Features.Communities.MarkCommunityRead;
using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class CommunityPostHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Record = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Communities } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records : ICommunityPosts
    {
        public List<string> Calls { get; } = [];

        public Task<Outcome<Guid>> CreateAsync(Guid userId, Guid communityId, Guid clientId, string text,
            DateTimeOffset now, CancellationToken cancellationToken) => DoneAsync("post " + text, Record);

        public Task<Outcome<Guid>> ReplyAsync(Guid userId, Guid postId, Guid clientId, string text, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("reply " + text, Record);

        public Task<Outcome<CommunityPost>> GetAsync(Guid userId, Guid postId, CancellationToken cancellationToken) =>
            DoneAsync<CommunityPost>("get", null!);

        public Task<IReadOnlyDictionary<Guid, Guid>> FindCommunitiesAsync(Guid userId,
            IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, Guid>>(new Dictionary<Guid, Guid>());

        public Task<Outcome<Page<CommunityPost>>> ListAsync(Guid userId, Guid communityId, PageRequest page,
            CancellationToken cancellationToken) => DoneAsync("posts", new Page<CommunityPost>([], null));

        public Task<Outcome<Page<CommunityReply>>> ListRepliesAsync(Guid userId, Guid postId, PageRequest page,
            CancellationToken cancellationToken) => DoneAsync("replies", new Page<CommunityReply>([], null));

        public Task<Refusal?> DeleteAsync(Guid userId, Guid postId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("delete post");

        public Task<Refusal?> DeleteReplyAsync(Guid userId, Guid replyId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("delete reply");

        public Task<Refusal?> MarkReadAsync(Guid userId, Guid communityId, Guid postId,
            CancellationToken cancellationToken) => DoneAsync("read");

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        private Task<Refusal?> DoneAsync(string call)
        {
            Calls.Add(call);
            return Task.FromResult<Refusal?>(null);
        }

        private Task<Outcome<T>> DoneAsync<T>(string call, T value)
        {
            Calls.Add(call);
            return Task.FromResult<Outcome<T>>(new Outcome<T>.Done(value));
        }
    }

    private static async Task<IReadOnlyList<Refusal?>> WriteAsync(Records records, string? text, Guid clientId, Rules? rules = null)
    {
        rules ??= new Rules();
        var gate = new FeatureGate(Caller, rules);
        var check = new PublicTextCheck(rules);
        return
        [
            ReasonOf(await new CreateCommunityPostHandler(gate, check, records, Clock)
                .HandleAsync(Record, clientId, text, default)),
            ReasonOf(await new CreateCommunityReplyHandler(gate, check, records, Clock)
                .HandleAsync(Record, clientId, text, default))
        ];
    }

    private static Refusal? ReasonOf(object? result) => result switch
    {
        null => null,
        Refusal refusal => refusal,
        _ => result.GetType().GetProperty("Reason")?.GetValue(result) as Refusal
    };

    // Members may share a link or number with each other; only banned words are refused.
    [Fact]
    public async Task ATextIsCleanedAndMayHoldALinkAsync()
    {
        var records = new Records();
        Assert.Equal([null, null], await WriteAsync(records, " See https://example.com\r\n9841234567 ", Record));
        Assert.Equal(["post See https://example.com\n9841234567", "reply See https://example.com\n9841234567"],
            records.Calls);
    }

    [Fact]
    public async Task AWrongTextReachesNothingAsync()
    {
        var records = new Records();
        foreach (var text in new[] { null, " ", "a\0b", new string('a', CommunityRules.PostMaxLength + 1) })
        {
            Assert.All(await WriteAsync(records, text, Record),
                reason => Assert.Equal(new Refusal.Invalid("text"), reason));
        }

        Assert.Equal([new Refusal.Invalid("clientPostId"), new Refusal.Invalid("clientReplyId")],
            await WriteAsync(records, "Hi", Guid.Empty));
        Assert.All(await WriteAsync(records, "Hi", Record, new Rules(allows: false)),
            reason => Assert.Equal(new Refusal.TextNotAllowed("text"), reason));
        var gate = new FeatureGate(Caller, new Rules());
        Assert.IsType<Refusal.Invalid>(
            ReasonOf(await new ListCommunityPostsHandler(gate, records).HandleAsync(Record, "x", null, default)));
        Assert.IsType<Refusal.Invalid>(
            ReasonOf(await new ListCommunityRepliesHandler(gate, records).HandleAsync(Record, null, 0, default)));
        Assert.Empty(records.Calls);
    }

    [Theory]
    [InlineData(false, false, "NotFound")]
    [InlineData(true, true, "Forbidden")]
    [InlineData(true, false, null)]
    public async Task EveryOperationAsksTheGateFirstAsync(bool open, bool outsider, string? expected)
    {
        var records = new Records();
        var rules = new Rules(open);
        var gate = new FeatureGate(outsider ? Outsider : Caller, rules);
        var check = new PublicTextCheck(rules);
        object?[] results =
        [
            await new CreateCommunityPostHandler(gate, check, records, Clock).HandleAsync(Record, Account, "a", default),
            await new CreateCommunityReplyHandler(gate, check, records, Clock).HandleAsync(Record, Account, "b", default),
            await new GetCommunityPostHandler(gate, records).HandleAsync(Record, default),
            await new ListCommunityPostsHandler(gate, records).HandleAsync(Record, null, null, default),
            await new ListCommunityRepliesHandler(gate, records).HandleAsync(Record, null, null, default),
            await new DeleteCommunityPostHandler(gate, records, Clock).HandleAsync(Record, default),
            await new DeleteCommunityReplyHandler(gate, records, Clock).HandleAsync(Record, default),
            await new MarkCommunityReadHandler(gate, records).HandleAsync(Record, Account, default)
        ];
        Assert.All(results, result => Assert.Equal(expected, ReasonOf(result)?.GetType().Name));
        Assert.Equal(expected is null
            ? ["post a", "reply b", "get", "posts", "replies", "delete post", "delete reply", "read"]
            : [], records.Calls);
    }
}
