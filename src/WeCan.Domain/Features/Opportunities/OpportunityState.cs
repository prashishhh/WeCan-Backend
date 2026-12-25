namespace WeCan.Domain.Features.Opportunities;

/// <summary>Where a listing stands. Values match <c>opportunities.state</c> and are never renumbered.</summary>
public enum OpportunityState
{
    /// <summary>Only its publisher sees it.</summary>
    Draft = 1,

    /// <summary>Staff look at it before others do (decision C20).</summary>
    Waiting = 2,

    /// <summary>Others find it.</summary>
    Published = 3,

    /// <summary>Closed by its publisher, with their account, or by staff.</summary>
    Closed = 4,

    /// <summary>Its closing time has passed.</summary>
    Expired = 5
}
