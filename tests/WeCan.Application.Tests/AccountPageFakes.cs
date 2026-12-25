using WeCan.Application.Features.Users.AccountPage;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Tests;

/// <summary>In-memory stand-ins for the account page.</summary>
internal static class AccountPageFakes
{
    /// <summary>What a banned person sees who has not appealed.</summary>
    public static readonly AccountStanding Banned = new(AccountStatus.Banned, DeletesAt: null,
        new OwnRestriction(RestrictionKind.Ban, ReportReason.Scam, RegistrationFakes.Now.AddDays(-1), EndsAt: null,
            AppealState.None));

    /// <summary>Records visits and accepts each proof once.</summary>
    public sealed class Visits : IAccountPageVisits
    {
        /// <summary>The state of the account, or null when there is none any more.</summary>
        public AccountStanding? Standing { get; set; }

        /// <summary>Whether an appeal is saved.</summary>
        public bool TakesAppeals { get; set; } = true;

        public List<(Guid User, string Token, string? Stamp, DateTimeOffset Expires)> Created { get; } = [];

        public Dictionary<string, ProvenAccount> Open { get; } = new(StringComparer.Ordinal);

        public List<(Guid User, string Text)> Appeals { get; } = [];

        public Task<AccountStanding?> FindStandingAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(Standing);

        public Task CreateAsync(Guid userId, string token, string? credentialStamp, DateTimeOffset now,
            DateTimeOffset expiresAt, CancellationToken cancellationToken)
        {
            Created.Add((userId, token, credentialStamp, expiresAt));
            Open.Add(token, new ProvenAccount(userId, credentialStamp));
            return Task.CompletedTask;
        }

        public Task<ProvenAccount?> UseAsync(string token, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(Open.Remove(token, out var account) ? account : null);

        public Task<bool> AppealAsync(Guid userId, string text, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Appeals.Add((userId, text));
            return Task.FromResult(TakesAppeals);
        }
    }
}
