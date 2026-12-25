using WeCan.Application.Features.Safety.BlockUser;
using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Features.Safety.ListBlocks;
using WeCan.Application.Features.Safety.ReportContent;
using WeCan.Application.Features.Safety.Reports;
using WeCan.Application.Features.Safety.UnblockUser;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Safety;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class SafetyHandlerTests
{
    private static readonly Guid Account = Guid.Parse("e6f7a8b9-c0d1-4e2f-8a3b-4c5d6e7f8a15");
    private static readonly Guid Other = Guid.Parse("f7a8b9c0-d1e2-4f3a-9b4c-5d6e7f8a9b26");
    private static readonly CallerIdentity Caller = new CallerIdentity.Account(Account, Guid.NewGuid());
    private static readonly CallerIdentity Outsider = new CallerIdentity.External("https://id.example.invalid", "a");
    private static readonly ReportContentCommand Good = new("profile", Other, "scam", " Asked for money. ");

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Blocks(BlockChange change = BlockChange.Done, bool eligible = true) : IBlocks
    {
        public List<string> Changes { get; } = [];

        public Task<BlockChange> BlockAsync(Guid userId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Changes.Add("block");
            return Task.FromResult(change);
        }

        public Task<BlockChange> UnblockAsync(Guid userId, Guid otherId, CancellationToken cancellationToken)
        {
            Changes.Add("unblock");
            return Task.FromResult(change);
        }

        public Task<Page<BlockedPerson>?> ListAsync(Guid userId, PageRequest page,
            CancellationToken cancellationToken) =>
            Task.FromResult(eligible ? new Page<BlockedPerson>([], null) : null);
    }

    private sealed class Reports(ReportFiling? filing = null) : IReports
    {
        public List<NewReport> Filed { get; } = [];

        public Task<ReportFiling> FileAsync(NewReport report, CancellationToken cancellationToken)
        {
            Filed.Add(report);
            return Task.FromResult(filing ?? new ReportFiling.Filed(Guid.NewGuid()));
        }
    }

    private static Task<BlockUserResult> BlockAsync(Blocks blocks, Guid other, CallerIdentity? caller = null) =>
        new BlockUserHandler(new CurrentCaller(caller ?? Caller), blocks, new RegistrationFakes.Clock())
            .HandleAsync(other, CancellationToken.None);

    private static Task<ReportContentResult> ReportAsync(Reports reports, ReportContentCommand command,
        CallerIdentity? caller = null) =>
        new ReportContentHandler(new CurrentCaller(caller ?? Caller), reports, new RegistrationFakes.Clock())
            .HandleAsync(command, CancellationToken.None);

    [Fact]
    public async Task BlockOutcomesAreMappedAsync()
    {
        Assert.IsType<BlockUserResult.Blocked>(await BlockAsync(new Blocks(), Other));
        Assert.IsType<BlockUserResult.NotFound>(await BlockAsync(new Blocks(BlockChange.NotFound), Other));
        Assert.IsType<BlockUserResult.NotEligible>(await BlockAsync(new Blocks(BlockChange.NotEligible), Other));
    }

    [Fact]
    public async Task NobodyBlocksThemselvesOrActsWithoutAnAccountAsync()
    {
        var blocks = new Blocks();

        Assert.IsType<BlockUserResult.Oneself>(await BlockAsync(blocks, Account));
        Assert.IsType<BlockUserResult.Forbidden>(await BlockAsync(blocks, Other, Outsider));
        Assert.IsType<UnblockUserResult.Forbidden>(await new UnblockUserHandler(new CurrentCaller(Outsider), blocks)
            .HandleAsync(Other, CancellationToken.None));
        Assert.Empty(blocks.Changes);
    }

    [Fact]
    public async Task UnblockOutcomesAreMappedAsync()
    {
        var outcome = (BlockChange change) => new UnblockUserHandler(new CurrentCaller(Caller), new Blocks(change))
            .HandleAsync(Other, CancellationToken.None);

        Assert.IsType<UnblockUserResult.Unblocked>(await outcome(BlockChange.Done));
        Assert.IsType<UnblockUserResult.NotEligible>(await outcome(BlockChange.NotEligible));
    }

    [Fact]
    public async Task ListOutcomesAreMappedAsync()
    {
        var list = (CallerIdentity caller, bool eligible, string? cursor, int? limit) =>
            new ListBlocksHandler(new CurrentCaller(caller), new Blocks(eligible: eligible))
                .HandleAsync(cursor, limit, CancellationToken.None);

        Assert.IsType<ListBlocksResult.Found>(await list(Caller, true, null, null));
        Assert.IsType<ListBlocksResult.NotEligible>(await list(Caller, false, null, null));
        Assert.IsType<ListBlocksResult.Invalid>(await list(Caller, true, "made up", null));
        Assert.IsType<ListBlocksResult.Invalid>(await list(Caller, true, null, 51));
        Assert.IsType<ListBlocksResult.Forbidden>(await list(Outsider, true, null, null));
    }

    [Fact]
    public async Task AGoodReportIsFiledAsync()
    {
        var reports = new Reports();

        Assert.IsType<ReportContentResult.Reported>(await ReportAsync(reports, Good));
        Assert.IsType<ReportContentResult.Reported>(await ReportAsync(reports, Good with { Note = "  " }));

        Assert.Equal((Account, ReportTarget.Profile, Other, ReportReason.Scam, "Asked for money."),
            (reports.Filed[0].ReporterId, reports.Filed[0].Target, reports.Filed[0].TargetId, reports.Filed[0].Reason,
                reports.Filed[0].Note!.Value));
        Assert.Null(reports.Filed[1].Note);
    }

    [Fact]
    public async Task ABadReportNeverReachesTheDatabaseAsync()
    {
        var reports = new Reports();

        Assert.IsType<ReportContentResult.InvalidTarget>(await ReportAsync(reports, Good with { TargetType = "cat" }));
        Assert.IsType<ReportContentResult.InvalidTarget>(await ReportAsync(reports, Good with { TargetId = Account }));
        Assert.IsType<ReportContentResult.InvalidReason>(await ReportAsync(reports, Good with { Reason = "bored" }));
        Assert.IsType<ReportContentResult.InvalidReason>(
            await ReportAsync(reports, Good with { Reason = "incorrect_place_data" }));
        Assert.IsType<ReportContentResult.InvalidNote>(
            await ReportAsync(reports, Good with { Note = new string('a', 501) }));
        Assert.IsType<ReportContentResult.Forbidden>(await ReportAsync(reports, Good, Outsider));
        Assert.Empty(reports.Filed);
    }

    [Fact]
    public async Task ReportOutcomesAreMappedAsync()
    {
        Assert.IsType<ReportContentResult.NotFound>(
            await ReportAsync(new Reports(new ReportFiling.NotFound()), Good));
        Assert.IsType<ReportContentResult.NotEligible>(
            await ReportAsync(new Reports(new ReportFiling.NotEligible()), Good));
        Assert.Equal(TimeSpan.FromHours(2), Assert.IsType<ReportContentResult.LimitReached>(
            await ReportAsync(new Reports(new ReportFiling.LimitReached(TimeSpan.FromHours(2))), Good)).RetryAfter);
    }
}
