namespace WeCan.Domain.Features.Media;

/// <summary>What a picture is for. The numbers are stored and never reused.</summary>
public enum PhotoPurpose : short
{
    /// <summary>A photo of a person's own profile.</summary>
    Profile = 1,

    /// <summary>The cover of an event.</summary>
    EventCover = 2,

    /// <summary>The cover of a community.</summary>
    CommunityCover = 3
}
