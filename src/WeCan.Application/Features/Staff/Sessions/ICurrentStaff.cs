namespace WeCan.Application.Features.Staff.Sessions;

/// <summary>Identifies the member of the team that made the request. An app user is never one.</summary>
public interface ICurrentStaff
{
    /// <summary>Returns null without a live staff session.</summary>
    StaffAccess? GetAccess();
}
