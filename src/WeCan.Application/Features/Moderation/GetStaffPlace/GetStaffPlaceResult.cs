using WeCan.Application.Features.Moderation.Places;

namespace WeCan.Application.Features.Moderation.GetStaffPlace;

/// <summary>The outcome of opening a place for the team. Contains no HTTP types.</summary>
public abstract record GetStaffPlaceResult
{
    private GetStaffPlaceResult() { }

    /// <summary>The place, whatever its state.</summary>
    public sealed record Found(StaffPlace Place) : GetStaffPlaceResult;

    /// <summary>There is no such place.</summary>
    public sealed record NotFound : GetStaffPlaceResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : GetStaffPlaceResult;
}
