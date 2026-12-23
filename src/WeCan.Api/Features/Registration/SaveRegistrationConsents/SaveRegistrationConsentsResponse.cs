namespace WeCan.Api.Features.Registration.SaveRegistrationConsents;

/// <summary>The decisions now saved on the draft, with the times the server recorded them.</summary>
public sealed record SaveRegistrationConsentsResponse(IReadOnlyList<SavedConsentResponse> Decisions, string NextStep);

/// <summary>One saved decision.</summary>
public sealed record SavedConsentResponse(Guid DocumentId, string DocumentType, string Version, string Action,
    DateTime RecordedAt);
