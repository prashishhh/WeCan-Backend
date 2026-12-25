namespace WeCan.Domain.Features.Users;

/// <summary>
/// One of the two public names of an account. Values match <c>name_requirements.name_kind</c> and are never renumbered.
/// </summary>
public enum NameKind : short
{
    /// <summary>The name shown to others.</summary>
    DisplayName = 1,

    /// <summary>The unique name.</summary>
    Username = 2
}
