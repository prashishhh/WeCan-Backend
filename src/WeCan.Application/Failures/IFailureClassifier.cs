namespace WeCan.Application.Failures;

/// <summary>
/// Recognizes failures raised by one external dependency, such as the database, and says whether they are temporary.
/// </summary>
/// <remarks>
/// Implementations live next to the dependency they understand, so the API never needs to know which driver raised a
/// failure. A classifier only inspects the failure; it never retries the operation. A temporary classification says
/// nothing about whether the work took effect: a connection lost during commit leaves the outcome unknown.
/// </remarks>
public interface IFailureClassifier
{
    /// <summary>Classifies <paramref name="failure"/>, or returns <see langword="null"/> when it is not recognized.</summary>
    /// <param name="failure">The unhandled failure, including any wrapping exceptions.</param>
    FailureClassification? Classify(Exception failure);
}

/// <summary>The outcome of classifying an unhandled failure.</summary>
/// <param name="Kind">Whether the failure is temporary and, if so, how.</param>
/// <param name="DiagnosticCode">
/// A short, fixed code that is safe to log, such as a PostgreSQL SQLSTATE. Never a message, value or identifier.
/// </param>
public sealed record FailureClassification(FailureKind Kind, string? DiagnosticCode = null);

/// <summary>How an unhandled failure is reported to the caller.</summary>
public enum FailureKind
{
    /// <summary>A defect or a permanent failure. Retrying the same request is not expected to help.</summary>
    Unexpected,

    /// <summary>A dependency is temporarily unreachable, overloaded or in conflict; a later attempt may succeed.</summary>
    Unavailable,

    /// <summary>A dependency did not answer within its time limit; a later attempt may succeed.</summary>
    TimedOut
}
