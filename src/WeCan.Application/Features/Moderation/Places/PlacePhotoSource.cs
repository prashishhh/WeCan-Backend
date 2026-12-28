using WeCan.Application.Features.Places.Places;
using WeCan.Domain.Features.Places;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Moderation.Places;

/// <summary>Where the photo of a place comes from, as the dashboard sent it.</summary>
/// <param name="Origin">The code of the reason why WeCan may show it.</param>
/// <param name="Source">Who took it or allowed it, or where it was found.</param>
/// <param name="CreditText">The credit, or null when nobody asks for one.</param>
/// <param name="CreditUrl">The page that the credit links to, or null without one.</param>
/// <param name="NobodyRecognisable">Whether the member of the team looked and nobody can be recognised in it.</param>
public sealed record PlacePhotoInput(string? Origin, string? Source, string? CreditText, string? CreditUrl,
    bool NobodyRecognisable);

/// <summary>The checked and cleaned form of <see cref="PlacePhotoInput"/>.</summary>
/// <param name="Origin">Why WeCan may show it.</param>
/// <param name="Source">Who took it or allowed it, or where it was found, on one line. For the team only.</param>
/// <param name="Credit">What the app shows with it, or null.</param>
public sealed record PlacePhotoSource(PlacePhotoOrigin Origin, string Source, PhotoCredit? Credit)
{
    /// <summary>The stable code of <see cref="Origin"/>.</summary>
    public string OriginCode => PlaceRules.Code(Origin);

    /// <summary>Returns the source, or null with the name of the first wrong field.</summary>
    internal static (PlacePhotoSource? Source, string Field) TryCreate(PlacePhotoInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (PlaceRules.PhotoOrigin(input.Origin) is not { } origin)
        {
            return (null, "origin");
        }

        if (PlainText.TryCleanLine(input.Source, PlaceRules.PhotoSourceMaxLength) is not { } source)
        {
            return (null, "source");
        }

        // An open licence always gets a credit, also where one would not ask for it.
        var hasCredit = origin is PlacePhotoOrigin.OpenLicence || !string.IsNullOrWhiteSpace(input.CreditText)
            || !string.IsNullOrWhiteSpace(input.CreditUrl);
        var text = PlainText.TryCleanLine(input.CreditText, PlaceRules.CreditTextMaxLength);
        if (hasCredit && text is null)
        {
            return (null, "creditText");
        }

        var url = PlaceRules.CreditUrl(input.CreditUrl);
        if (hasCredit && url is null)
        {
            return (null, "creditUrl");
        }

        return input.NobodyRecognisable
            ? (new PlacePhotoSource(origin, source, hasCredit ? new PhotoCredit(text!, url!) : null), "")
            : (null, "nobodyRecognisable");
    }
}

/// <summary>The cover of a place, as the team sees it.</summary>
/// <param name="Links">Where to open it.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="AddedAt">When the team added it.</param>
public sealed record StaffPlaceCover(Media.Storage.PhotoLinks Links, PlacePhotoSource Source, DateTimeOffset AddedAt);
