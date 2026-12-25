using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;

namespace WeCan.Application.Tests;

/// <summary>In-memory stand-ins for the account deletion ports.</summary>
internal static class AccountDeletionFakes
{
    public sealed class Deletions : IAccountDeletions
    {
        public DeletionRequestOutcome RequestOutcome { get; set; } =
            new DeletionRequestOutcome.Scheduled(RegistrationFakes.Now.AddDays(30), "person@example.com", 2);

        public DateTimeOffset? Pending { get; set; }

        public DeletionCancelOutcome CancelOutcome { get; set; } = new DeletionCancelOutcome.Expired();

        public IReadOnlyList<CompletedDeletion> Due { get; set; } = [];

        public List<(Guid User, Guid Session, DateTimeOffset Since)> Requests { get; } = [];

        public List<(Guid User, string Token, string? Stamp, DateTimeOffset Expires)> Choices { get; } = [];

        public List<string> Cancels { get; } = [];

        public Task<DeletionRequestOutcome> RequestAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Requests.Add((userId, sessionId, signedInSince));
            return Task.FromResult(RequestOutcome);
        }

        public List<(Guid User, string? Stamp)> ProvenRequests { get; } = [];

        public List<(Guid User, string? Stamp)> ProvenCancels { get; } = [];

        public Task<DeletionRequestOutcome> RequestProvenAsync(Guid userId, string? credentialStamp,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            ProvenRequests.Add((userId, credentialStamp));
            return Task.FromResult(RequestOutcome);
        }

        public Task<DeletionCancelOutcome> CancelProvenAsync(Guid userId, string? credentialStamp, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            ProvenCancels.Add((userId, credentialStamp));
            return Task.FromResult(CancelOutcome);
        }

        public Task<DateTimeOffset?> FindPendingAsync(Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(Pending);

        public Task CreateCancelChoiceAsync(Guid userId, string token, string? credentialStamp, DateTimeOffset now,
            DateTimeOffset expiresAt, CancellationToken cancellationToken)
        {
            Choices.Add((userId, token, credentialStamp, expiresAt));
            return Task.CompletedTask;
        }

        public Task<DeletionCancelOutcome> CancelAsync(string token, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Cancels.Add(token);
            return Task.FromResult(CancelOutcome);
        }

        public Task<IReadOnlyList<CompletedDeletion>> CompleteDueAsync(DateTimeOffset now, int limit,
            CancellationToken cancellationToken) => Task.FromResult(Due);
    }

    public sealed class Apple(AppleRevocation outcome = AppleRevocation.NotLinked) : IAppleAccessRevocation
    {
        public List<Guid> Revoked { get; } = [];

        public Task<AppleRevocation> RevokeAsync(Guid userId, CancellationToken cancellationToken)
        {
            Revoked.Add(userId);
            return Task.FromResult(outcome);
        }
    }

    public sealed class Mail(bool accept = true) : IAccountDeletionEmailSender
    {
        public List<(string Email, DeletionNotice Notice, DateTimeOffset DeletesAt)> Sent { get; } = [];

        public Task<bool> SendDeletionNoticeAsync(string email, DeletionNotice notice, DateTimeOffset deletesAt,
            CancellationToken cancellationToken)
        {
            Sent.Add((email, notice, deletesAt));
            return Task.FromResult(accept);
        }
    }

    public sealed class Events : IAccountEvents
    {
        public List<(string Type, Guid User)> Recorded { get; } = [];

        public Task RecordAsync(string eventType, Guid userId, DateTimeOffset occurredAt,
            CancellationToken cancellationToken)
        {
            Recorded.Add((eventType, userId));
            return Task.CompletedTask;
        }
    }

    public sealed class Deactivations : IAccountDeactivations
    {
        public DeactivationOutcome Outcome { get; set; } = new DeactivationOutcome.Deactivated("person@example.com", 2);

        public bool Deactivated { get; set; }

        public ReactivationOutcome ReactivateOutcome { get; set; } = new ReactivationOutcome.Expired();

        public List<(Guid User, Guid Session, DateTimeOffset Since)> Requests { get; } = [];

        public List<(Guid User, string Token, string? Stamp, DateTimeOffset Expires)> Choices { get; } = [];

        public List<string> Reactivations { get; } = [];

        public Task<DeactivationOutcome> DeactivateAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Requests.Add((userId, sessionId, signedInSince));
            return Task.FromResult(Outcome);
        }

        public Task<bool> IsDeactivatedAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Deactivated);

        public Task CreateReactivationChoiceAsync(Guid userId, string token, string? credentialStamp,
            DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
        {
            Choices.Add((userId, token, credentialStamp, expiresAt));
            return Task.CompletedTask;
        }

        public Task<ReactivationOutcome> ReactivateAsync(string token, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Reactivations.Add(token);
            return Task.FromResult(ReactivateOutcome);
        }
    }

    public sealed class DeactivationMail(bool accept = true) : IAccountDeactivationEmailSender
    {
        public List<(string Email, DeactivationNotice Notice)> Sent { get; } = [];

        public Task<bool> SendDeactivationNoticeAsync(string email, DeactivationNotice notice,
            DateTimeOffset changedAt, CancellationToken cancellationToken)
        {
            Sent.Add((email, notice));
            return Task.FromResult(accept);
        }
    }

    public sealed class AppleTokens : IAppleRefreshTokens
    {
        public List<(string Subject, string Token)> Stored { get; } = [];

        public Task StoreAsync(string subject, string refreshToken, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Stored.Add((subject, refreshToken));
            return Task.CompletedTask;
        }
    }
}
