namespace WeCan.Application.Features.Moderation.StaffAlerts;

/// <summary>Finds which members of the team have to hear about urgent and late report cases, on the staff role.</summary>
public interface IStaffAlerts
{
    /// <summary>
    /// Passes on what the team was not told yet. When no email could be sent, nothing is marked and the next run tries
    /// again.
    /// </summary>
    /// <param name="now">The present moment.</param>
    /// <param name="sendAsync">Sends one alert to one address and returns whether it was accepted.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>How many alerts were sent.</returns>
    Task<int> DeliverAsync(DateTimeOffset now, Func<string, StaffAlert, CancellationToken, Task<bool>> sendAsync,
        CancellationToken cancellationToken);
}

/// <summary>What one member of the team is told: only how many cases, never what they are about.</summary>
/// <param name="Critical">New cases in which somebody may be in danger now.</param>
/// <param name="Urgent">Other new urgent cases.</param>
/// <param name="Overdue">Cases that wait too long. Only managers hear of them.</param>
public sealed record StaffAlert(int Critical, int Urgent, int Overdue);
