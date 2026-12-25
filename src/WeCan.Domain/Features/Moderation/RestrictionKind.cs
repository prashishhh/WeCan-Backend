namespace WeCan.Domain.Features.Moderation;

/// <summary>A restriction of an account. Values match <c>account_restrictions.kind</c> and are never renumbered.</summary>
public enum RestrictionKind : short
{
    /// <summary>Ends by itself on a date.</summary>
    Suspension = 1,

    /// <summary>Lasts until a manager takes it back.</summary>
    Ban = 2
}
