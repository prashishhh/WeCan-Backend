namespace WeCan.Api.Features.Registration.GetRegistrationProgress;

/// <summary>Published document reference and required consent action. Null indicates an optional choice.</summary>
public sealed record RegistrationDocumentResponse(Guid DocumentId, string DocumentType, string Version,
    Uri DocumentUrl, string? RequiredAction);
