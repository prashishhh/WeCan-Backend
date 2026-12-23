using WeCan.Application.Features.Registration;

namespace WeCan.Api.Features.Registration;

/// <summary>Supplies the authenticated draft to application handlers without exposing the bearer token.</summary>
internal sealed class HttpCurrentRegistration(IHttpContextAccessor accessor) : ICurrentRegistration
{
    public RegistrationAccess? GetAccess() => RegistrationAuthentication.Access(accessor.HttpContext?.User);
}
