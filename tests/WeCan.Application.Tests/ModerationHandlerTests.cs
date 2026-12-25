using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.BanAccount;
using WeCan.Application.Features.Moderation.Appeals;
using WeCan.Application.Features.Moderation.BanRecords;
using WeCan.Application.Features.Moderation.DecideAppeal;
using WeCan.Application.Features.Moderation.DecideSignUpReview;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.DismissReportCase;
using WeCan.Application.Features.Moderation.LiftAccountRestriction;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Moderation.SuspendAccount;
using WeCan.Application.Features.Moderation.WarnAccount;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using Xunit;

namespace WeCan.Application.Tests;

/// <summary>Who may decide what, and that people are told only about decisions that were saved.</summary>
public sealed class ModerationHandlerTests
{
    private const string Email = "bikash@example.com";
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly Restrictions restrictions = new();
    private readonly Mail mail = new();
    private readonly Clock clock = new();

    [Fact]
    public async Task OnlyAManagerWithARecentCodeBansAsync()
    {
        Assert.IsType<DecisionResult.Forbidden>(await BanAsync(null));
        Assert.IsType<DecisionResult.Forbidden>(await BanAsync(Access(StaffRole.Staff)));
        Assert.IsType<DecisionResult.ConfirmationRequired>(
            await BanAsync(Access(StaffRole.Manager, Now - StaffRules.ConfirmedFor)));
        Assert.Empty(restrictions.Calls);
        Assert.IsType<DecisionResult.Decided>(await BanAsync(Access(StaffRole.Manager)));
        Assert.Equal(["ban"], restrictions.Calls);
        Assert.Equal([new ModerationNotice.Banned(ReportReason.Scam)], mail.Sent);
    }

    [Theory]
    [InlineData(StaffRole.Staff, 0, false)]
    [InlineData(StaffRole.Manager, 0, true)]
    [InlineData(StaffRole.Manager, 10, false)]
    public async Task OnlyAManagerWithARecentCodeMayEndABanAsync(StaffRole role, int minutes, bool expected)
    {
        await LiftAsync(Access(role, Now.AddMinutes(-minutes)));
        Assert.Equal([$"lift {expected}"], restrictions.Calls);
    }

    [Fact]
    public async Task ABanThatStaysAsksForWhatIsMissingAsync()
    {
        restrictions.Outcome = new DecisionOutcome.BanStays();
        Assert.IsType<DecisionResult.Forbidden>(await LiftAsync(Access(StaffRole.Staff)));
        Assert.IsType<DecisionResult.ConfirmationRequired>(await LiftAsync(Access(StaffRole.Manager)));
        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task AnAppealIsAnsweredByEmailAndABanNeedsAConfirmedManagerAsync()
    {
        var appeals = new Appeals();
        Task<DecisionResult> DecideAsync(StaffAccess? access, bool? accept, string? reason = "Looked again") =>
            new DecideAppealHandler(new Caller(access), appeals, mail, clock)
                .HandleAsync(Guid.NewGuid(), accept, reason, CancellationToken.None);

        Assert.IsType<DecisionResult.Decided>(await DecideAsync(Access(StaffRole.Staff), accept: true));
        Assert.IsType<DecisionResult.Decided>(await DecideAsync(Access(StaffRole.Staff), accept: false));
        Assert.Equal([new ModerationNotice.RestrictionEnded(), new ModerationNotice.AppealRefused()], mail.Sent);
        Assert.Equal([(true, false), (false, false)], appeals.Calls);

        Assert.IsType<DecisionResult.Forbidden>(await DecideAsync(access: null, accept: true));
        Assert.Equal(new DecisionResult.Invalid("accept"), await DecideAsync(Access(StaffRole.Staff), accept: null));
        Assert.Equal(new DecisionResult.Invalid("reason"), await DecideAsync(Access(StaffRole.Staff), true, " "));
        Assert.Equal(2, appeals.Calls.Count);

        appeals.Outcome = new DecisionOutcome.OtherPersonNeeded();
        Assert.IsType<DecisionResult.OtherPersonNeeded>(await DecideAsync(Access(StaffRole.Staff), accept: true));
        appeals.Outcome = new DecisionOutcome.BanStays();
        Assert.IsType<DecisionResult.Forbidden>(await DecideAsync(Access(StaffRole.Staff), accept: true));
        Assert.IsType<DecisionResult.ConfirmationRequired>(await DecideAsync(Access(StaffRole.Manager), accept: true));
        Assert.Equal(2, mail.Sent.Count);
    }

    [Fact]
    public async Task OnlyAConfirmedManagerAnswersAMatchWithABannedPersonAsync()
    {
        var records = new BanRecords();
        Task<DecisionResult> DecideAsync(StaffAccess? access, string? answer = "ban_ends", string? reason = "Looked") =>
            new DecideSignUpReviewHandler(new Caller(access), records, clock)
                .HandleAsync(Guid.NewGuid(), answer, reason, CancellationToken.None);

        Assert.IsType<DecisionResult.Forbidden>(await DecideAsync(access: null));
        Assert.IsType<DecisionResult.Forbidden>(await DecideAsync(Access(StaffRole.Staff)));
        Assert.Equal(new DecisionResult.Invalid("answer"), await DecideAsync(Access(StaffRole.Manager), "yes"));
        Assert.Equal(new DecisionResult.Invalid("reason"), await DecideAsync(Access(StaffRole.Manager), reason: ""));
        Assert.IsType<DecisionResult.ConfirmationRequired>(
            await DecideAsync(Access(StaffRole.Manager, Now.AddMinutes(-10))));
        Assert.Empty(records.Answers);

        Assert.IsType<DecisionResult.Decided>(await DecideAsync(Access(StaffRole.Manager), "different_person"));
        Assert.Equal([SignUpReviewAnswer.DifferentPerson], records.Answers);
    }

    [Fact]
    public async Task ASuspensionEndsAfterWholeDaysAsync()
    {
        var handler = new SuspendAccountHandler(new Caller(Access(StaffRole.Staff)), restrictions, mail, clock);
        Assert.IsType<DecisionResult.Decided>(await handler.HandleAsync(Command(), 90, CancellationToken.None));
        Assert.Equal([new ModerationNotice.Suspended(ReportReason.Scam, Now.AddDays(90))], mail.Sent);
        Assert.Equal(new DecisionResult.Invalid("days"),
            await handler.HandleAsync(Command(), 91, CancellationToken.None));
        Assert.Single(restrictions.Calls);
    }

    [Fact]
    public async Task NobodyIsToldAboutADecisionThatWasNotSavedAsync()
    {
        var handler = new WarnAccountHandler(new Caller(Access(StaffRole.Staff)), restrictions, mail, clock);
        foreach (var outcome in new DecisionOutcome[]
        {
            new DecisionOutcome.NotFound(), new DecisionOutcome.ConflictOfInterest(), new DecisionOutcome.Done(null)
        })
        {
            restrictions.Outcome = outcome;
            await handler.HandleAsync(Command(), CancellationToken.None);
        }

        Assert.Empty(mail.Sent);
    }

    [Fact]
    public async Task TheReasonAndTheSeenReportsAreCheckedBeforeTheDatabaseAsync()
    {
        var cases = new Cases();
        var handler = new DismissReportCaseHandler(new Caller(Access(StaffRole.Staff)), cases, clock);
        Assert.Equal(new DecisionResult.Invalid("reportCount"),
            await handler.HandleAsync(Guid.NewGuid(), 0, "Fine", CancellationToken.None));
        Assert.Equal(new DecisionResult.Invalid("reason"),
            await handler.HandleAsync(Guid.NewGuid(), 1, "  ", CancellationToken.None));
        Assert.Equal(0, cases.Decided);
        Assert.IsType<DecisionResult.Decided>(
            await handler.HandleAsync(Guid.NewGuid(), 1, "Fine", CancellationToken.None));
    }

    [Fact]
    public async Task EverybodyWhoseSuspensionEndedIsToldAsync()
    {
        restrictions.Due.Add(new EndedSuspension(Guid.NewGuid(), Email));
        restrictions.Due.Add(new EndedSuspension(Guid.NewGuid(), null));
        Assert.Equal(2, await new RestrictionCleanup(restrictions, mail, clock).RunAsync(CancellationToken.None));
        Assert.Equal([new ModerationNotice.RestrictionEnded()], mail.Sent);
    }

    [Fact]
    public async Task CopiesAreKeptForTwelveMonthsAsync()
    {
        var cases = new Cases();
        await new ReportCopyCleanup(cases, clock).RunAsync(CancellationToken.None);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero), cases.Before);
    }

    private static StaffAccess Access(StaffRole role, DateTimeOffset? confirmedAt = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), role, confirmedAt ?? Now);

    private static AccountActionCommand Command() => new(Guid.NewGuid(), CaseId: null, "scam", "Asked for money");

    private Task<DecisionResult> BanAsync(StaffAccess? access) =>
        new BanAccountHandler(new Caller(access), restrictions, mail, clock)
            .HandleAsync(Command(), CancellationToken.None);

    private Task<DecisionResult> LiftAsync(StaffAccess access) =>
        new LiftAccountRestrictionHandler(new Caller(access), restrictions, mail, clock)
            .HandleAsync(Guid.NewGuid(), "A mistake", CancellationToken.None);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Caller(StaffAccess? access) : ICurrentStaff
    {
        public StaffAccess? GetAccess() => access;
    }

    private sealed class Mail : IModerationEmailSender
    {
        public List<ModerationNotice> Sent { get; } = [];

        public Task<bool> SendModerationNoticeAsync(string email, ModerationNotice notice,
            CancellationToken cancellationToken)
        {
            Assert.Equal(Email, email);
            Sent.Add(notice);
            return Task.FromResult(true);
        }
    }

    private sealed class Restrictions : IAccountRestrictions
    {
        public List<string> Calls { get; } = [];

        public List<EndedSuspension> Due { get; } = [];

        public DecisionOutcome Outcome { get; set; } = new DecisionOutcome.Done(Email, 1);

        public Task<DecisionOutcome> WarnAsync(AccountAction action, CancellationToken cancellationToken) =>
            Decide("warn");

        public Task<DecisionOutcome> RequireNewNameAsync(AccountAction action, NameKind kind,
            CancellationToken cancellationToken) => Decide($"name {kind}");

        public Task<DecisionOutcome> SuspendAsync(AccountAction action, DateTimeOffset endsAt,
            CancellationToken cancellationToken) => Decide("suspend");

        public Task<DecisionOutcome> BanAsync(AccountAction action, CancellationToken cancellationToken) =>
            Decide("ban");

        public Task<DecisionOutcome> LiftAsync(Guid userId, bool mayEndBan, StaffDecision decision,
            CancellationToken cancellationToken) => Decide($"lift {mayEndBan}");

        public Task<IReadOnlyList<EndedSuspension>> EndDueAsync(DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<EndedSuspension>>(Due);

        private Task<DecisionOutcome> Decide(string call)
        {
            Calls.Add(call);
            return Task.FromResult(Outcome);
        }
    }

    private sealed class BanRecords : IBanRecords
    {
        public List<SignUpReviewAnswer> Answers { get; } = [];

        public Task<SignUpReview?> OpenAsync(Guid staffId, Guid reviewId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DecisionOutcome> DecideAsync(Guid reviewId, SignUpReviewAnswer answer, StaffDecision decision,
            CancellationToken cancellationToken)
        {
            Answers.Add(answer);
            return Task.FromResult<DecisionOutcome>(new DecisionOutcome.Done());
        }

        public Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> RemoveTextsAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> RemoveOldAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Appeals : IAppeals
    {
        public List<(bool Accept, bool MayDecideBan)> Calls { get; } = [];

        public DecisionOutcome Outcome { get; set; } = new DecisionOutcome.Done(Email);

        public Task<Appeal?> OpenAsync(Guid staffId, Guid appealId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<DecisionOutcome> DecideAsync(Guid appealId, bool accept, bool mayDecideBan, StaffDecision decision,
            CancellationToken cancellationToken)
        {
            Calls.Add((accept, mayDecideBan));
            return Task.FromResult(Outcome);
        }

        public Task<int> RemoveTextsAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Cases : IReportCases
    {
        public int Decided { get; private set; }

        public DateTimeOffset Before { get; private set; }

        public Task<ReportCase?> OpenAsync(StaffAccess by, Guid caseId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult<ReportCase?>(null);

        public Task<DecisionOutcome> DismissAsync(Guid caseId, int seenReports, StaffDecision decision,
            CancellationToken cancellationToken)
        {
            Decided++;
            return Task.FromResult<DecisionOutcome>(new DecisionOutcome.Done());
        }

        public Task<DecisionOutcome> RemoveContentAsync(Guid caseId, ReportReason rule, StaffDecision decision,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> RemoveCopiesAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken)
        {
            Before = closedBefore;
            return Task.FromResult(0);
        }
    }
}
