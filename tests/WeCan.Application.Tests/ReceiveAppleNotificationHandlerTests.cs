using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.AppleNotifications;
using WeCan.Application.Features.Users.ReceiveAppleNotification;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class ReceiveAppleNotificationHandlerTests
{
    private static readonly Guid Account = Guid.Parse("b3c4d5e6-f7a8-4b9c-8d0e-1f2a3b4c5d11");
    private const string Subject = "001234.abcdef.1234";

    private sealed class Reader(AppleNotification? notification) : IAppleNotificationReader
    {
        public List<string> Read { get; } = [];

        public Task<AppleNotification?> ReadAsync(string payload, CancellationToken cancellationToken)
        {
            Read.Add(payload);
            return Task.FromResult(notification);
        }
    }

    private sealed class Changes(AppleIdentityChange change) : IAppleIdentityChanges
    {
        public List<(string Kind, string Subject)> Applied { get; } = [];

        public Task<AppleIdentityChange> RevokeConsentAsync(string subject, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Applied.Add(("consent", subject));
            return Task.FromResult(change);
        }

        public Task<AppleIdentityChange> RemoveAppleIdAsync(string subject, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Applied.Add(("deleted", subject));
            return Task.FromResult(change);
        }
    }

    private sealed class LoginEventLog : ILoginEvents
    {
        public Task RecordAsync(string eventType, Guid? userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static (ReceiveAppleNotificationHandler Handler, SignInMethodFakes.Mail LinkMail,
        AccountDeletionFakes.Mail DeletionMail) Create(IAppleNotificationReader reader, IAppleIdentityChanges changes)
    {
        var linkMail = new SignInMethodFakes.Mail();
        var deletionMail = new AccountDeletionFakes.Mail();
        return (new ReceiveAppleNotificationHandler(reader, changes,
            SignInMethodFakes.Notices(linkMail, new LoginEventLog()),
            new DeletionNotices(deletionMail, new AccountDeletionFakes.Events()), new RegistrationFakes.Clock()),
            linkMail, deletionMail);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AMissingPayloadIsRejectedUnreadAsync(string? payload)
    {
        var reader = new Reader(new AppleNotification(AppleNotificationType.AppleIdDeleted, Subject));
        var changes = new Changes(new AppleIdentityChange.NotLinked());

        var result = await Create(reader, changes).Handler.HandleAsync(new ReceiveAppleNotificationCommand(payload),
            CancellationToken.None);

        Assert.Equal(ReceiveAppleNotificationResult.Rejected, result);
        Assert.Empty(reader.Read);
        Assert.Empty(changes.Applied);
    }

    [Fact]
    public async Task ATokenAppleDidNotSignChangesNothingAsync()
    {
        var changes = new Changes(new AppleIdentityChange.NotLinked());

        var result = await Create(new Reader(null), changes).Handler.HandleAsync(
            new ReceiveAppleNotificationCommand("token"), CancellationToken.None);

        Assert.Equal(ReceiveAppleNotificationResult.Rejected, result);
        Assert.Empty(changes.Applied);
    }

    [Theory]
    [InlineData(AppleNotificationType.ConsentRevoked, "consent")]
    [InlineData(AppleNotificationType.AppleIdDeleted, "deleted")]
    public async Task EachTypeAppliesItsChangeAsync(AppleNotificationType type, string kind)
    {
        var changes = new Changes(new AppleIdentityChange.SignedOut(Account));
        var (handler, linkMail, deletionMail) = Create(new Reader(new AppleNotification(type, Subject)), changes);

        var result = await handler.HandleAsync(new ReceiveAppleNotificationCommand("token"), CancellationToken.None);

        Assert.Equal(ReceiveAppleNotificationResult.Accepted, result);
        Assert.Equal((kind, Subject), Assert.Single(changes.Applied));
        Assert.Empty(linkMail.Sent);
        Assert.Empty(deletionMail.Sent);
    }

    [Theory]
    [InlineData(AppleNotificationType.EmailEnabled)]
    [InlineData(AppleNotificationType.EmailDisabled)]
    [InlineData(AppleNotificationType.Other)]
    public async Task OtherTypesAreAcceptedWithoutAChangeAsync(AppleNotificationType type)
    {
        var changes = new Changes(new AppleIdentityChange.NotLinked());

        var result = await Create(new Reader(new AppleNotification(type, Subject)), changes).Handler.HandleAsync(
            new ReceiveAppleNotificationCommand("token"), CancellationToken.None);

        Assert.Equal(ReceiveAppleNotificationResult.Accepted, result);
        Assert.Empty(changes.Applied);
    }

    [Fact]
    public async Task AnUnlinkedAppleIdIsReportedToTheAccountAsync()
    {
        var changes = new Changes(new AppleIdentityChange.Unlinked(Account, "person@example.com"));
        var (handler, linkMail, _) = Create(
            new Reader(new AppleNotification(AppleNotificationType.AppleIdDeleted, Subject)), changes);

        await handler.HandleAsync(new ReceiveAppleNotificationCommand("token"), CancellationToken.None);

        Assert.Equal(("person@example.com", "Apple", false), Assert.Single(linkMail.Sent));
    }

    [Fact]
    public async Task AScheduledDeletionSendsTheDeletionNoticeAsync()
    {
        var dueAt = RegistrationFakes.Now.AddDays(30);
        var changes = new Changes(new AppleIdentityChange.DeletionScheduled(Account, "person@example.com", dueAt));
        var (handler, _, deletionMail) = Create(
            new Reader(new AppleNotification(AppleNotificationType.AppleIdDeleted, Subject)), changes);

        await handler.HandleAsync(new ReceiveAppleNotificationCommand("token"), CancellationToken.None);

        Assert.Equal(("person@example.com", DeletionNotice.AppleIdDeleted, dueAt), Assert.Single(deletionMail.Sent));
    }

    [Fact]
    public void TheNotificationNeverPrintsTheAppleIdentifier() =>
        Assert.DoesNotContain(Subject,
            new AppleNotification(AppleNotificationType.ConsentRevoked, Subject).ToString(), StringComparison.Ordinal);
}
