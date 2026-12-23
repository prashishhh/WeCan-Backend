namespace WeCan.Application.Features.Registration.GetRegistrationProgress;

/// <summary>Private, confirmed draft fields. Do not include the applicant's details in diagnostics.</summary>
public sealed record RegistrationProgress(DateTimeOffset DraftExpiresAt, string? FullName, string? DisplayName,
    DateOnly? DateOfBirth, string? Username, IReadOnlyList<RegistrationDocument> Documents)
{
    /// <summary>Consent collection follows username selection. A saved candidate has no reservation.</summary>
    public string NextStep => FullName is null || DisplayName is null || DateOfBirth is null
        ? "personalDetails" : Username is null ? "username" : "consents";

    public override string ToString() => nameof(RegistrationProgress);
}
