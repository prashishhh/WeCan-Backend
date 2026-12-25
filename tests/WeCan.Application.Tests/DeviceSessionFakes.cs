using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Application.Tests;

internal static class DeviceSessionFakes
{
    public static readonly Guid SessionId = Guid.Parse("6f1c2b3a-4d5e-4f60-8a7b-9c0d1e2f3a01");
    public const string AuthorizationId = "7a2b3c4d-5e6f-4a70-8b9c-0d1e2f3a4b02";

    /// <summary>A device admission over the given fakes, with a confirmed address and an accepting mailer.</summary>
    public static DeviceAdmission Admission(IDeviceSessions sessions, ILoginEvents events, TimeProvider clock,
        Mail? mail = null, AccountDeletionFakes.Deletions? deletions = null,
        AccountDeletionFakes.Deactivations? deactivations = null, AccountPageFakes.Visits? visits = null) =>
        new(sessions, events, new Emails(), mail ?? new Mail(), deletions ?? new AccountDeletionFakes.Deletions(),
            deactivations ?? new AccountDeletionFakes.Deactivations(),
            new AccountPageOpening(visits ?? new AccountPageFakes.Visits(), clock), clock);

    /// <summary>Records admissions and answers with a configured outcome.</summary>
    public sealed class Sessions : IDeviceSessions
    {
        public SessionAdmission Outcome { get; set; } =
            new SessionAdmission.Admitted(SessionId, AuthorizationId, RegistrationFakes.Now.AddDays(90));

        public List<NewSession> Admitted { get; } = [];
        public List<(Guid User, string Token, DateTimeOffset Expires)> Selections { get; } = [];

        public List<string?> SelectionStamps { get; } = [];

        /// <summary>The stamp every consumed selection carries.</summary>
        public string? OpenStamp { get; set; } = "stamp-1";
        public Dictionary<string, Guid> Open { get; } = new(StringComparer.Ordinal);
        public DateTimeOffset? RenewedUntil { get; set; }
        public bool Live { get; set; }
        public List<(Guid Session, Guid User, DateTimeOffset Now)> Checked { get; } = [];
        public IReadOnlyList<ActiveSession>? Listed { get; set; } = [];
        public int? SignedOutCount { get; set; } = 1;
        public List<(Guid User, SignOutScope Scope)> SignOuts { get; } = [];

        public Task<SessionAdmission> AdmitAsync(NewSession session, CancellationToken cancellationToken)
        {
            Admitted.Add(session);
            return Task.FromResult(Outcome);
        }

        public Task CreateSelectionAsync(Guid userId, string token, DateTimeOffset now, DateTimeOffset expiresAt,
            string? credentialStamp, CancellationToken cancellationToken)
        {
            Selections.Add((userId, token, expiresAt));
            SelectionStamps.Add(credentialStamp);
            return Task.CompletedTask;
        }

        public Task<ConsumedSelection?> ConsumeSelectionAsync(string token, DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(Open.Remove(token, out var user) ? new ConsumedSelection(user, OpenStamp) : null);

        public Task<DateTimeOffset?> RenewAsync(Guid sessionId, Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(RenewedUntil);

        public Task<bool> IsLiveAsync(Guid sessionId, Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Checked.Add((sessionId, userId, now));
            return Task.FromResult(Live);
        }

        public Task<IReadOnlyList<ActiveSession>?> ListAsync(Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(Listed);

        public Task<int?> SignOutAsync(Guid userId, SignOutScope scope, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            SignOuts.Add((userId, scope));
            return Task.FromResult(SignedOutCount);
        }
    }

    /// <summary>Answers every account with the same confirmed address.</summary>
    public sealed class Emails(string? address = "person@example.invalid") : IAccountEmails
    {
        public Task<string?> FindConfirmedAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(address);
    }

    /// <summary>Records new-device notices and answers with a configured delivery result.</summary>
    public sealed class Mail(bool accepted = true) : INewDeviceEmailSender
    {
        public List<(string Email, string Device, DateTimeOffset At)> Sent { get; } = [];

        public Task<bool> SendNewDeviceAsync(string email, string deviceLabel, DateTimeOffset signedInAt,
            CancellationToken cancellationToken)
        {
            Sent.Add((email, deviceLabel, signedInAt));
            return Task.FromResult(accepted);
        }
    }
}
