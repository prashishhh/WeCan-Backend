using WeCan.Application.Features.Moderation.Decisions;

namespace WeCan.Application.Features.Moderation.AddPlace;

/// <summary>The outcome of adding a place. Contains no HTTP types.</summary>
public abstract record AddPlaceResult
{
    private AddPlaceResult() { }

    /// <summary>It is saved.</summary>
    public sealed record Added(Guid PlaceId) : AddPlaceResult;

    /// <summary>It is not, for a reason that every decision of staff shares.</summary>
    public sealed record Refused(DecisionResult Reason) : AddPlaceResult;
}
