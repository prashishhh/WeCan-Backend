using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Places;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Moderation.Places;

/// <summary>What the list of the team shows about a place.</summary>
/// <param name="Id">Its identifier.</param>
/// <param name="Name">Its name.</param>
/// <param name="CategoryCode">What it is.</param>
/// <param name="Address">Its address, or null when only the area is known.</param>
/// <param name="Area">The city or municipality it lies in.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="State">Whether people see it.</param>
public sealed record StaffPlaceCard(Guid Id, string Name, string CategoryCode, string? Address, AreaChoice Area,
    PlaceSource Source, PlaceState State)
{
    /// <summary>The stable code of <see cref="Source"/>.</summary>
    public string SourceCode => PlaceRules.Code(Source);

    /// <summary>The stable code of <see cref="State"/>.</summary>
    public string StateCode => PlaceRules.Code(State);
}

/// <summary>Everything the team sees of a place.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Latitude">Its position.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="OpeningHours">As people see them, or null.</param>
/// <param name="Facilities">What it offers, by code.</param>
/// <param name="ExternalId">The entry at OpenStreetMap, or null for one the team added.</param>
/// <param name="CheckedAt">When the team last looked at it, or null.</param>
/// <param name="MissingSince">Since when the source does not have it, or null.</param>
/// <param name="CorrectedAt">When the team last corrected it, or null.</param>
/// <param name="Corrections">The corrected fields.</param>
/// <param name="ReportCount">How many open reports there are.</param>
/// <param name="Reports">The oldest of them.</param>
/// <param name="Cover">Its photo, or null without one.</param>
public sealed record StaffPlace(StaffPlaceCard Card, decimal Latitude, decimal Longitude, string? OpeningHours,
    IReadOnlyList<string> Facilities, string? ExternalId, DateTimeOffset? CheckedAt, DateTimeOffset? MissingSince,
    DateTimeOffset? CorrectedAt, IReadOnlyList<PlaceCorrection> Corrections, int ReportCount,
    IReadOnlyList<PlaceReport> Reports, StaffPlaceCover? Cover);

/// <summary>One corrected field. Null values are empty ones.</summary>
/// <param name="Field">Its name, as in the request that corrects a place.</param>
/// <param name="Shown">What people see.</param>
/// <param name="Source">What the source says now.</param>
/// <param name="SourceBefore">What the source said when the team decided.</param>
public sealed record PlaceCorrection(string Field, string? Shown, string? Source, string? SourceBefore)
{
    /// <summary>Whether the source says something else since, so that the team should look again.</summary>
    public bool IsNew => Source != SourceBefore;
}

/// <summary>One open report. The team does not see who sent it.</summary>
/// <param name="Reason">What is wrong.</param>
/// <param name="Note">What the reporter wrote, or null.</param>
/// <param name="At">When.</param>
public sealed record PlaceReport(ReportReason Reason, string? Note, DateTimeOffset At)
{
    /// <summary>The stable code of <see cref="Reason"/>.</summary>
    public string ReasonCode => ReportCodes.Code(Reason);
}
