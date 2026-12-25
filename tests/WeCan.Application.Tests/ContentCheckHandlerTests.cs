using WeCan.Application.Features.Moderation.ApproveContent;
using WeCan.Application.Features.Moderation.ContentChecks;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.GetContentCheck;
using WeCan.Application.Features.Moderation.GetOwnerlessCommunity;
using WeCan.Application.Features.Moderation.NameCommunityOwner;
using WeCan.Application.Features.Moderation.OwnerlessCommunities;
using WeCan.Application.Features.Moderation.RefuseContent;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;
using Xunit;

namespace WeCan.Application.Tests;

/// <summary>The checks before staff decide about new content and about communities without an owner.</summary>
public sealed class ContentCheckHandlerTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly StaffAccess Staff = new(Guid.NewGuid(), Guid.NewGuid(), StaffRole.Staff, Now);
    private readonly Records records = new();
    private readonly Clock clock = new();

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task ARefusalTellsTheOwnerWhyAsync(string? message)
    {
        var refuse = new RefuseContentHandler(new Caller(Staff), records, clock);
        Assert.Equal(new DecisionResult.Invalid("message"), await refuse.HandleAsync(Guid.NewGuid(), message, default));
        var name = new NameCommunityOwnerHandler(new Caller(Staff), records, clock);
        Assert.Equal(new DecisionResult.Invalid("reason"),
            await name.HandleAsync(Guid.NewGuid(), Guid.NewGuid(), message, default));
        Assert.Empty(records.Calls);
        Assert.IsType<DecisionResult.Decided>(await refuse.HandleAsync(Guid.NewGuid(), " Say more ", default));
        Assert.Equal(["refuse Say more"], records.Calls);
    }

    [Fact]
    public async Task OnlyStaffReadAndDecideAsync()
    {
        var nobody = new Caller(null);
        Assert.IsType<GetContentCheckResult.Forbidden>(
            await new GetContentCheckHandler(nobody, records).HandleAsync(Guid.NewGuid(), default));
        Assert.IsType<GetOwnerlessCommunityResult.Forbidden>(
            await new GetOwnerlessCommunityHandler(nobody, records).HandleAsync(Guid.NewGuid(), default));
        Assert.IsType<DecisionResult.Forbidden>(
            await new ApproveContentHandler(nobody, records, clock).HandleAsync(Guid.NewGuid(), default));
        Assert.IsType<DecisionResult.Forbidden>(
            await new RefuseContentHandler(nobody, records, clock).HandleAsync(Guid.NewGuid(), "No", default));
        Assert.IsType<DecisionResult.Forbidden>(
            await new NameCommunityOwnerHandler(nobody, records, clock)
                .HandleAsync(Guid.NewGuid(), Guid.NewGuid(), "Why", default));
        Assert.Empty(records.Calls);
        Assert.IsType<DecisionResult.Decided>(
            await new ApproveContentHandler(new Caller(Staff), records, clock).HandleAsync(Guid.NewGuid(), default));
        Assert.Equal(["approve"], records.Calls);
    }

    [Fact]
    public async Task DecidedChecksAreKeptForTwelveMonthsAsync()
    {
        await new ContentCheckCleanup(records, clock).RunAsync(CancellationToken.None);
        Assert.Equal(["remove 2026-01-01"], records.Calls);
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Caller(StaffAccess? access) : ICurrentStaff
    {
        public StaffAccess? GetAccess() => access;
    }

    private sealed class Records : IContentChecks, IOwnerlessCommunities
    {
        public List<string> Calls { get; } = [];

        public Task<ContentCheck?> FindAsync(Guid staffId, Guid checkId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<DecisionOutcome> DecideAsync(Guid checkId, bool approve, StaffDecision decision,
            CancellationToken cancellationToken) =>
            DoneAsync(approve ? "approve" : $"refuse {decision.Reason?.Value}");

        public Task<int> RemoveDecidedAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken)
        {
            Calls.Add($"remove {decidedBefore:yyyy-MM-dd}");
            return Task.FromResult(0);
        }

        Task<OwnerlessCommunity?> IOwnerlessCommunities.FindAsync(Guid staffId, Guid communityId,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DecisionOutcome> NameOwnerAsync(Guid communityId, Guid userId, StaffDecision decision,
            CancellationToken cancellationToken) => DoneAsync("name");

        private Task<DecisionOutcome> DoneAsync(string call)
        {
            Calls.Add(call);
            return Task.FromResult<DecisionOutcome>(new DecisionOutcome.Done());
        }
    }
}
