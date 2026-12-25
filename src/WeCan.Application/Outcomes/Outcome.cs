namespace WeCan.Application.Outcomes;

/// <summary>What an operation that returns something ended with.</summary>
/// <remarks>An operation that returns nothing answers with a <see cref="Refusal"/>, or null when it was done.</remarks>
/// <typeparam name="T">What it returns.</typeparam>
public abstract record Outcome<T>
{
    private Outcome() { }

    /// <summary>It was done, now or already.</summary>
    /// <param name="Value">What it returns.</param>
    public sealed record Done(T Value) : Outcome<T>;

    /// <summary>Nothing changed.</summary>
    /// <param name="Reason">Why.</param>
    public sealed record Refused(Refusal Reason) : Outcome<T>;
}
