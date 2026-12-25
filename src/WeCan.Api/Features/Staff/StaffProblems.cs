using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;

namespace WeCan.Api.Features.Staff;

/// <summary>Error answers shared by the staff routes.</summary>
internal static class StaffProblems
{
    /// <summary>A sensitive action needs a new code from the authenticator app first.</summary>
    public static ObjectResult ConfirmationRequired(ControllerBase controller) =>
        DiscoveryProblems.Coded(controller, StatusCodes.Status403Forbidden, "confirmation_required");

    /// <summary>A field is missing or not usable. The dashboard marks the one named in <c>field</c>.</summary>
    public static ObjectResult Invalid(ControllerBase controller, string field) =>
        DiscoveryProblems.Coded(controller, StatusCodes.Status400BadRequest, "invalid_input", ("field", field));

    /// <summary>The address a sign-in or an invitation comes from, for its attempt limit.</summary>
    public static string ClientAddress(ControllerBase controller) =>
        controller.HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
