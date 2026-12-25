using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Api.Features.Staff;

/// <summary>Supplies the signed-in member of the team to application handlers without exposing the bearer.</summary>
internal sealed class HttpCurrentStaff(IHttpContextAccessor accessor) : ICurrentStaff
{
    public StaffAccess? GetAccess() => StaffAuthentication.Access(accessor.HttpContext?.User);
}
