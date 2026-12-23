namespace WeCan.Api.Features.Registration.GetRegistrationProgress;

/// <summary>Confirmed fields for resuming signup. Unfinished fields are null. The draft deadline is UTC.</summary>
public sealed record GetRegistrationProgressResponse(string NextStep, DateTime DraftExpiresAt, string? FullName,
    string? DisplayName, DateOnly? DateOfBirth, string? Username, IReadOnlyList<RegistrationDocumentResponse> Documents)
{
    public override string ToString() => nameof(GetRegistrationProgressResponse);
}
