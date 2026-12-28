namespace WeCan.Domain.Features.Places;

/// <summary>Why WeCan may show the photo of a place. The numbers are stored and never reused.</summary>
public enum PlacePhotoOrigin : short
{
    /// <summary>Somebody on the team took it.</summary>
    OwnPhoto = 1,

    /// <summary>The person who owns it allowed WeCan to use it.</summary>
    Permission = 2,

    /// <summary>Its licence lets everybody use it, with a credit.</summary>
    OpenLicence = 3
}
