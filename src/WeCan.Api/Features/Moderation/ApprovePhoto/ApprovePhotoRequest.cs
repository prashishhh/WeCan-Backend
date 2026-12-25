namespace WeCan.Api.Features.Moderation.ApprovePhoto;

/// <summary>What the check found.</summary>
/// <param name="ShowsFace">Whether the photo shows the person's own face. Required.</param>
public sealed record ApprovePhotoRequest(bool? ShowsFace);
