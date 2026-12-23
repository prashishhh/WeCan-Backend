namespace WeCan.Application.Features.Registration.SaveRegistrationConsents;

/// <summary>The applicant's decisions, as received from the client and not yet validated.</summary>
public sealed record SaveRegistrationConsentsCommand(IReadOnlyList<ConsentDecisionInput>? Decisions);

/// <summary>One decision as sent by the client.</summary>
/// <param name="DocumentId">The document version the applicant was shown.</param>
/// <param name="Version">The version label the applicant was shown. Must match the document.</param>
/// <param name="Action">The wire name of the decision, such as <c>accept</c>.</param>
public sealed record ConsentDecisionInput(Guid DocumentId, string? Version, string? Action);
