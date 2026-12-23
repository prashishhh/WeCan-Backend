namespace WeCan.Application.Features.Registration.GetRegistrationProgress;

/// <summary>A published document for the consent screen. Optional marketing never implies a decision.</summary>
public sealed record RegistrationDocument(Guid DocumentId, string DocumentType, string Version, Uri DocumentUrl)
{
    /// <summary>The mandatory action for this document, or null for an optional opt-in.</summary>
    public string? RequiredAction => DocumentType switch
    {
        "terms" => "accept",
        "privacy" => "acknowledge",
        "marketing" => null,
        _ => throw new InvalidOperationException("Unexpected registration document type.")
    };
}
