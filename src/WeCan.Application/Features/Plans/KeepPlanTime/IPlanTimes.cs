namespace WeCan.Application.Features.Plans.KeepPlanTime;

/// <summary>A feature whose plans have a start and an end.</summary>
/// <remarks>No rule waits for it: every read and action compares the time itself.</remarks>
public interface IPlanTimes
{
    /// <summary>Reminds of the plans that start soon and completes those that are over. Returns their number.</summary>
    Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken);
}
