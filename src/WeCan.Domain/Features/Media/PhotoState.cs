namespace WeCan.Domain.Features.Media;

/// <summary>Where a photo stands. The numbers are stored and never reused.</summary>
public enum PhotoState : short
{
    /// <summary>It waits for its check. Only its owner and staff see it.</summary>
    Waiting = 1,

    /// <summary>It passed the check, and others may see it.</summary>
    Approved = 2,

    /// <summary>It did not pass the check. Nobody but its owner sees it.</summary>
    Refused = 3,

    /// <summary>Its owner or staff took it away. Its files are deleted within the hour.</summary>
    Removed = 4
}
