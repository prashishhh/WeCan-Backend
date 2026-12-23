using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.SaveRegistrationConsents;

/// <summary>
/// Records the applicant's terms, privacy and marketing decisions on the draft. Times are taken on the server.
/// </summary>
/// <remarks>
/// Nothing is assumed: a decision exists only when the client sends it. Repeating the same request changes nothing,
/// and leaving out marketing removes any earlier opt-in.
/// </remarks>
public sealed class SaveRegistrationConsentsHandler(ICurrentRegistration caller, IRegistrationConsents consents)
{
    /// <summary>The most decisions one request may carry. Registration collects three document types.</summary>
    public const int MaxDecisions = 3;

    /// <summary>Runs the operation.</summary>
    public async Task<ConsentsOutcome> HandleAsync(SaveRegistrationConsentsCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new ConsentsOutcome.VerificationRequired();
        }

        if (command.Decisions is not { Count: > 0 and <= MaxDecisions } inputs)
        {
            return new ConsentsOutcome.Invalid();
        }

        var decisions = new List<ConsentDecision>(inputs.Count);
        foreach (var input in inputs)
        {
            if (input is null || input.DocumentId == Guid.Empty || string.IsNullOrWhiteSpace(input.Version)
                || RegistrationConsents.ParseAction(input.Action) is not { } action)
            {
                return new ConsentsOutcome.Invalid();
            }

            decisions.Add(new ConsentDecision(input.DocumentId, input.Version, action));
        }

        if (decisions.Select(decision => decision.DocumentId).Distinct().Count() != decisions.Count)
        {
            return new ConsentsOutcome.Invalid();
        }

        return await consents.SaveAsync(access, decisions, cancellationToken);
    }
}
