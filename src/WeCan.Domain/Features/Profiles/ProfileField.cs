namespace WeCan.Domain.Features.Profiles;

/// <summary>A part of the Discovery profile that is required before it can be shown to others (decision C6).</summary>
public enum ProfileField
{
    /// <summary>At least one intent.</summary>
    Intents,

    /// <summary>At least one interest.</summary>
    Interests,

    /// <summary>The city or municipality.</summary>
    Area,

    /// <summary>The bio.</summary>
    Bio,

    /// <summary>A photo that staff approved.</summary>
    Photo
}
