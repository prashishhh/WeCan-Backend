namespace WeCan.Application.Features.Moderation.Decisions;

/// <summary>
/// The outcome of a decision about a case or an account. The decisions share it, because the dashboard handles their
/// answers in the same way. Contains no HTTP types.
/// </summary>
public abstract record DecisionResult
{
    private DecisionResult() { }

    /// <summary>The decision is made and recorded.</summary>
    public sealed record Decided : DecisionResult;

    /// <summary>A field is missing or not usable.</summary>
    public sealed record Invalid(string Field) : DecisionResult;

    /// <summary>There is no such open case, or no such account.</summary>
    public sealed record NotFound : DecisionResult;

    /// <summary>Somebody else on the team has to decide about this person.</summary>
    public sealed record ConflictOfInterest : DecisionResult;

    /// <summary>More reports arrived since the case was opened on the screen.</summary>
    public sealed record CaseChanged : DecisionResult;

    /// <summary>The account is suspended or banned already.</summary>
    public sealed record AlreadyRestricted : DecisionResult;

    /// <summary>The person has to choose this name already.</summary>
    public sealed record AlreadyRequired : DecisionResult;

    /// <summary>The account is neither suspended nor banned.</summary>
    public sealed record NotRestricted : DecisionResult;

    /// <summary>The new photo would replace the only one that shows the person's face.</summary>
    public sealed record MainPhotoNeedsFace : DecisionResult;

    /// <summary>The source lost the place, so it is either listed or hidden.</summary>
    public sealed record PlaceUndecided : DecisionResult;

    /// <summary>Somebody who did not restrict the account has to decide about the appeal.</summary>
    public sealed record OtherPersonNeeded : DecisionResult;

    /// <summary>The last code from the authenticator app is too old for this.</summary>
    public sealed record ConfirmationRequired : DecisionResult;

    /// <summary>The caller is not on the team, or not a manager where one is needed.</summary>
    public sealed record Forbidden : DecisionResult;

    /// <summary>Every outcome except a ban that stays, which only lifting a restriction can meet.</summary>
    internal static DecisionResult From(DecisionOutcome outcome) => outcome switch
    {
        DecisionOutcome.Done => new Decided(),
        DecisionOutcome.NotFound => new NotFound(),
        DecisionOutcome.ConflictOfInterest => new ConflictOfInterest(),
        DecisionOutcome.CaseChanged => new CaseChanged(),
        DecisionOutcome.AlreadyRestricted => new AlreadyRestricted(),
        DecisionOutcome.AlreadyRequired => new AlreadyRequired(),
        DecisionOutcome.NotRestricted => new NotRestricted(),
        DecisionOutcome.MainPhotoNeedsFace => new MainPhotoNeedsFace(),
        DecisionOutcome.OtherPersonNeeded => new OtherPersonNeeded(),
        DecisionOutcome.WrongRefusal => new Invalid("refusal"),
        DecisionOutcome.PlaceUndecided => new PlaceUndecided(),
        DecisionOutcome.OutsideNepal => new Invalid("position"),
        DecisionOutcome.UnknownCategory => new Invalid("category"),
        _ => throw new InvalidOperationException("Unexpected decision outcome.")
    };
}
