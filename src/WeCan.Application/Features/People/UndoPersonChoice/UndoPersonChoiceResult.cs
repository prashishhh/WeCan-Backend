namespace WeCan.Application.Features.People.UndoPersonChoice;

/// <summary>The outcome of taking back a choice about a card. Contains no HTTP types.</summary>
public abstract record UndoPersonChoiceResult
{
    private UndoPersonChoiceResult() { }

    /// <summary>The caller has no choice about this person any more, or never had one.</summary>
    public sealed record Undone : UndoPersonChoiceResult;

    /// <summary>People or swiping is switched off.</summary>
    public sealed record NotFound : UndoPersonChoiceResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : UndoPersonChoiceResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : UndoPersonChoiceResult;
}
