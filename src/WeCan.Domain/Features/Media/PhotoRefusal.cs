namespace WeCan.Domain.Features.Media;

/// <summary>Why a photo did not pass its check. The person is told. The numbers are stored and never reused.</summary>
public enum PhotoRefusal : short
{
    /// <summary>It does not show the person: only somebody else, a cartoon, a pet or an object (decision C38).</summary>
    NotYourself = 1,

    /// <summary>It is too dark, blurred or covered to tell who it shows.</summary>
    Unclear = 2,

    /// <summary>It is sexual, violent, hateful or breaks another rule on content.</summary>
    Objectionable = 3,

    /// <summary>It holds a phone number, an address, a code to scan or an advertisement.</summary>
    ContactDetails = 4
}
