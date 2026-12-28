using WeCan.Api.Features.Media;
using WeCan.Application.Features.Moderation.Places;

namespace WeCan.Api.Features.Moderation.GetStaffPlace;

/// <summary>Everything the team sees of a place.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Latitude">Its position.</param>
/// <param name="Longitude">Its position.</param>
/// <param name="OpeningHours">As people see them, or null.</param>
/// <param name="Facilities">What it offers.</param>
/// <param name="SourceUrl">The entry at OpenStreetMap, or null for a place the team added.</param>
/// <param name="CheckedAt">When the team last looked at it, in UTC, or null.</param>
/// <param name="MissingSince">Since when OpenStreetMap does not have it, in UTC, or null.</param>
/// <param name="CorrectedAt">When the team last corrected it, in UTC, or null.</param>
/// <param name="Corrections">The corrected fields beside what OpenStreetMap says.</param>
/// <param name="ReportCount">How many open reports there are. A decision sends it back.</param>
/// <param name="Reports">The oldest 50 of them, without who sent them.</param>
/// <param name="Cover">Its photo and where that comes from, or null without one.</param>
public sealed record StaffPlaceResponse(StaffPlaceCardResponse Card, decimal Latitude, decimal Longitude,
    string? OpeningHours, IReadOnlyList<string> Facilities, string? SourceUrl, DateTimeOffset? CheckedAt,
    DateTimeOffset? MissingSince, DateTimeOffset? CorrectedAt, IReadOnlyList<PlaceCorrectionResponse> Corrections,
    int ReportCount, IReadOnlyList<PlaceReportResponse> Reports, StaffPlaceCoverResponse? Cover)
{
    /// <summary>Maps the application's place to the contract.</summary>
    internal static StaffPlaceResponse From(StaffPlace place) => new(StaffPlaceCardResponse.From(place.Card),
        place.Latitude, place.Longitude, place.OpeningHours, place.Facilities,
        place.ExternalId is { } entry ? $"https://www.openstreetmap.org/{entry}" : null, place.CheckedAt,
        place.MissingSince, place.CorrectedAt,
        [.. place.Corrections.Select(item => new PlaceCorrectionResponse(item.Field, item.Shown, item.Source,
            item.SourceBefore, item.IsNew))],
        place.ReportCount,
        [.. place.Reports.Select(report => new PlaceReportResponse(report.ReasonCode, report.Note, report.At))],
        place.Cover is { } cover ? StaffPlaceCoverResponse.From(cover) : null);
}

/// <summary>The cover of a place, as the team sees it.</summary>
/// <param name="Links">Where to open it.</param>
/// <param name="Origin">own_photo, permission or open_licence.</param>
/// <param name="Source">Who took or allowed it, or the page it comes from.</param>
/// <param name="CreditText">The credit that the app shows, or null.</param>
/// <param name="CreditUrl">The page that the credit links to, or null.</param>
/// <param name="AddedAt">When the team added it, in UTC.</param>
public sealed record StaffPlaceCoverResponse(PhotoLinksResponse Links, string Origin, string Source,
    string? CreditText, string? CreditUrl, DateTimeOffset AddedAt)
{
    /// <summary>Maps the application's cover to the contract.</summary>
    internal static StaffPlaceCoverResponse From(StaffPlaceCover cover) => new(PhotoLinksResponse.From(cover.Links),
        cover.Source.OriginCode, cover.Source.Source, cover.Source.Credit?.Text, cover.Source.Credit?.Url,
        cover.AddedAt);
}

/// <summary>One corrected field.</summary>
/// <param name="Field">Its name in the content of a place, or area, which follows from the position.</param>
/// <param name="Shown">What people see, or null for nothing.</param>
/// <param name="Source">What OpenStreetMap says now.</param>
/// <param name="SourceBefore">What it said when the team decided.</param>
/// <param name="IsNew">Whether it says something else since, so that the team should look again.</param>
public sealed record PlaceCorrectionResponse(string Field, string? Shown, string? Source, string? SourceBefore,
    bool IsNew);

/// <summary>One open report about a place.</summary>
/// <param name="Reason">incorrect_place_data, scam, unsafe_activity or objectionable_content.</param>
/// <param name="Note">What the reporter wrote, or null.</param>
/// <param name="ReportedAt">When, in UTC.</param>
public sealed record PlaceReportResponse(string Reason, string? Note, DateTimeOffset ReportedAt);
