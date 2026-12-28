using WeCan.Application.Features.Moderation.Places;

namespace WeCan.Api.Features.Moderation.SetPlaceCover;

/// <summary>The cover of a place, sent as multipart/form-data.</summary>
public sealed class PlaceCoverRequest
{
    /// <summary>A JPEG, PNG or WebP file of at most 10 MB. Its name and type are ignored; its content decides.</summary>
    public IFormFile? File { get; init; }

    /// <summary>own_photo when the team took it, permission when its owner allowed it, or open_licence.</summary>
    public string? Origin { get; init; }

    /// <summary>Who took or allowed it, or the page it comes from, up to 300 characters. Only the team sees it.</summary>
    public string? Source { get; init; }

    /// <summary>The credit that the app shows, up to 200 characters. Required for open_licence.</summary>
    public string? CreditText { get; init; }

    /// <summary>The https address that the credit links to. Required with creditText.</summary>
    public string? CreditUrl { get; init; }

    /// <summary>True when the sender looked at the picture and nobody can be recognised in it.</summary>
    public bool NobodyRecognisable { get; init; }

    /// <summary>Maps the form to the application's input.</summary>
    internal PlacePhotoInput ToInput() => new(Origin, Source, CreditText, CreditUrl, NobodyRecognisable);
}
