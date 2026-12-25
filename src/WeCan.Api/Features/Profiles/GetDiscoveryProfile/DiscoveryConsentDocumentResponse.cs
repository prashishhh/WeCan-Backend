namespace WeCan.Api.Features.Profiles.GetDiscoveryProfile;

/// <summary>The published document that explains what appearing in Discovery shows to others.</summary>
/// <param name="DocumentId">The identifier to send back when the person accepts it.</param>
/// <param name="Version">The published version.</param>
/// <param name="Url">Where the app opens the document.</param>
public sealed record DiscoveryConsentDocumentResponse(Guid DocumentId, string Version, Uri Url);
