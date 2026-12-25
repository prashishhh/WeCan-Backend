namespace WeCan.Domain.Features.Opportunities;

/// <summary>Where people work together. Values match <c>opportunities.arrangement</c> and are never renumbered.</summary>
public enum WorkArrangement
{
    /// <summary>At one place.</summary>
    InPerson = 1,

    /// <summary>From anywhere.</summary>
    Remote = 2,

    /// <summary>Either way, or a mix of the two.</summary>
    Both = 3
}
