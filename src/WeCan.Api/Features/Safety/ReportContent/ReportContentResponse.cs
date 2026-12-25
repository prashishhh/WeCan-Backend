namespace WeCan.Api.Features.Safety.ReportContent;

/// <summary>The recorded report.</summary>
/// <param name="ReportId">Its identifier, which the person can quote when they contact support.</param>
public sealed record ReportContentResponse(Guid ReportId);
