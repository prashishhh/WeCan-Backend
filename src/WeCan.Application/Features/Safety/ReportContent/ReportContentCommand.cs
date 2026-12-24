namespace WeCan.Application.Features.Safety.ReportContent;

/// <summary>An unchecked report, as the app sent it.</summary>
public sealed record ReportContentCommand(string? TargetType, Guid TargetId, string? Reason, string? Note);
