namespace WeCan.Application.Features.Moderation.Decisions;

/// <summary>What became of a decision in the database.</summary>
public abstract record DecisionOutcome
{
    private DecisionOutcome() { }

    /// <summary>The decision is saved and recorded.</summary>
    /// <param name="Email">The confirmed address of the person it is about, when they have one.</param>
    /// <param name="SignedOut">How many devices were signed out.</param>
    public sealed record Done(string? Email = null, int SignedOut = 0) : DecisionOutcome;

    /// <summary>There is no such open case, or no such account.</summary>
    public sealed record NotFound : DecisionOutcome;

    /// <summary>The person is the decider, a connection of theirs or on the team.</summary>
    public sealed record ConflictOfInterest : DecisionOutcome;

    /// <summary>More reports arrived than the decider has seen.</summary>
    public sealed record CaseChanged : DecisionOutcome;

    /// <summary>The account is suspended or banned already.</summary>
    public sealed record AlreadyRestricted : DecisionOutcome;

    /// <summary>The person has to choose this name already.</summary>
    public sealed record AlreadyRequired : DecisionOutcome;

    /// <summary>The account is neither suspended nor banned.</summary>
    public sealed record NotRestricted : DecisionOutcome;

    /// <summary>The new photo would replace the only one that shows the person's face.</summary>
    public sealed record MainPhotoNeedsFace : DecisionOutcome;

    /// <summary>A cover cannot be refused because it does not show the person.</summary>
    public sealed record WrongRefusal : DecisionOutcome;

    /// <summary>The source lost the place, so it is either listed or hidden.</summary>
    public sealed record PlaceUndecided : DecisionOutcome;

    /// <summary>The position lies outside Nepal.</summary>
    public sealed record OutsideNepal : DecisionOutcome;

    /// <summary>There is no such category.</summary>
    public sealed record UnknownCategory : DecisionOutcome;

    /// <summary>The decider restricted the account, and somebody else on the team can decide about the appeal.</summary>
    public sealed record OtherPersonNeeded : DecisionOutcome;

    /// <summary>Only a manager with a recent code takes a ban back.</summary>
    public sealed record BanStays : DecisionOutcome;
}
