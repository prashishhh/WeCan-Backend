namespace WeCan.Domain.Features.Communities;

/// <summary>Whom a community is for. Values match <c>communities.scope</c> and are never renumbered.</summary>
public enum CommunityScope
{
    /// <summary>One city or municipality.</summary>
    Local = 1,

    /// <summary>A wider region. Naming a city or municipality is optional.</summary>
    Regional = 2,

    /// <summary>Everywhere. It names no area.</summary>
    Global = 3
}
