using WeCan.Application.Features.Login.Sessions;

namespace WeCan.Application.Tests;

internal static class DeviceSessionFakes
{
    public static readonly Guid SessionId = Guid.Parse("6f1c2b3a-4d5e-4f60-8a7b-9c0d1e2f3a01");
    public const string AuthorizationId = "7a2b3c4d-5e6f-4a70-8b9c-0d1e2f3a4b02";

    /// <summary>Records admissions and answers with a configured outcome.</summary>
    public sealed class Sessions : IDeviceSessions
    {
        public SessionAdmission Outcome { get; set; } =
            new SessionAdmission.Admitted(SessionId, AuthorizationId, RegistrationFakes.Now.AddDays(90));

        public List<NewSession> Admitted { get; } = [];
        public List<(Guid User, string Token, DateTimeOffset Expires)> Selections { get; } = [];
        public Dictionary<string, Guid> Open { get; } = new(StringComparer.Ordinal);
        public DateTimeOffset? RenewedUntil { get; set; }
        public bool Live { get; set; }
        public List<(Guid Session, Guid User, DateTimeOffset Now)> Checked { get; } = [];

        public Task<SessionAdmission> AdmitAsync(NewSession session, CancellationToken cancellationToken)
        {
            Admitted.Add(session);
            return Task.FromResult(Outcome);
        }

        public Task CreateSelectionAsync(Guid userId, string token, DateTimeOffset now, DateTimeOffset expiresAt,
            CancellationToken cancellationToken)
        {
            Selections.Add((userId, token, expiresAt));
            return Task.CompletedTask;
        }

        public Task<Guid?> ConsumeSelectionAsync(string token, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Open.Remove(token, out var user) ? user : (Guid?)null);

        public Task<DateTimeOffset?> RenewAsync(Guid sessionId, Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(RenewedUntil);

        public Task<bool> IsLiveAsync(Guid sessionId, Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Checked.Add((sessionId, userId, now));
            return Task.FromResult(Live);
        }
    }
}
