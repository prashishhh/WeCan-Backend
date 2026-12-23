using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Domain.Tests;

public sealed class RegistrationRetentionTests
{
    [Fact]
    public void SendHistoryOutlivesTheLongestQuotaWindow() =>
        Assert.True(RegistrationRetention.SendHistory > SendQuota.Day);

    [Fact]
    public void CleanupNeverRacesTheDeadlinesItEnforces()
    {
        // The grace period must exceed any plausible clock difference and the job must run well inside a draft's life.
        Assert.True(RegistrationRetention.Grace >= TimeSpan.FromMinutes(30));
        Assert.True(RegistrationRetention.Interval < PendingRegistration.Lifetime);
        Assert.Equal(TimeSpan.FromDays(180), RegistrationRetention.SecurityEvents);
        Assert.InRange(RegistrationRetention.BatchSize * RegistrationRetention.MaxBatchesPerRun, 10_000, 1_000_000);
    }

    [Theory]
    [InlineData(RegistrationEvents.Started)]
    [InlineData(RegistrationEvents.CodeRejected)]
    [InlineData(RegistrationEvents.Verified)]
    [InlineData(RegistrationEvents.Completed)]
    public void EventTypesMatchTheStoredFormat(string type) =>
        Assert.Matches(@"^[a-z]+(\.[a-z_]+)*$", type);
}
