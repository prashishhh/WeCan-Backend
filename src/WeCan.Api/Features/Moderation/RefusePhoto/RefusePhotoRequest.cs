namespace WeCan.Api.Features.Moderation.RefusePhoto;

/// <summary>Why a photo is refused.</summary>
/// <param name="Refusal">not_yourself, unclear, objectionable or contact_details. The person is told.</param>
public sealed record RefusePhotoRequest(string? Refusal);
