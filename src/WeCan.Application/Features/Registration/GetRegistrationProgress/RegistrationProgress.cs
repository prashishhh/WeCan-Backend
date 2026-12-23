namespace WeCan.Application.Features.Registration.GetRegistrationProgress;

/// <summary>Private, confirmed draft fields. Do not include the applicant's details in diagnostics.</summary>
public sealed record RegistrationProgress(DateTimeOffset DraftExpiresAt, string? FullName, string? DisplayName,
    DateOnly? DateOfBirth, string? Username, IReadOnlyList<RegistrationDocument> Documents,
    bool ConsentsSaved = false)
{
    /// <summary>
    /// Consent collection follows username selection; completion follows saved terms and privacy decisions that no
    /// newer material version has replaced. A saved candidate has no reservation.
    /// </summary>
    public string NextStep => FullName is null || DisplayName is null || DateOfBirth is null
        ? "personalDetails" : Username is null ? "username" : ConsentsSaved ? "complete" : "consents";

    public override string ToString() => nameof(RegistrationProgress);
}
