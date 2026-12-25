namespace WeCan.Api.Features.Moderation.RemovePhoto;

/// <summary>Why an approved photo is taken away.</summary>
/// <param name="CaseId">The report case it answers, which is closed with it, or null.</param>
/// <param name="Rule">The code of the broken rule, one of the report reasons. The person is told.</param>
/// <param name="Reason">Why, up to 500 characters. It is kept on record for the team.</param>
public sealed record RemovePhotoRequest(Guid? CaseId, string? Rule, string? Reason);
