using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using WeCan.Api.Common;
using WeCan.Application.Features.Staff.AuthenticateStaff;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Api.Features.Staff;

/// <summary>Authenticates a staff bearer, on staff routes only (decision 0006).</summary>
/// <remarks>
/// An access token of the app never matches a staff session, and a staff bearer means nothing to the routes of the app.
/// The session and the account are read from the database for every request, so closing an account works at once.
/// </remarks>
internal sealed class StaffAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Staff";

    public static bool IsStaffRoute(HttpContext context) => context.GetEndpoint()?.Metadata
        .GetOrderedMetadata<IAuthorizeData>().Any(data => data.Policy is Policies.WorkAsStaff or Policies.ManageStaff) == true;

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // The handler exists only while the token server is on. Without it no staff route answers.
        if (!IsStaffRoute(Context) || Request.Headers.Authorization.Count != 1
            || !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization[0], out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || Context.RequestServices.GetService<AuthenticateStaffHandler>() is not { } handler
            || await handler.HandleAsync(header.Parameter, Context.RequestAborted) is not { } access)
        {
            return AuthenticateResult.NoResult();
        }

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new StaffIdentity(access)),
            SchemeName));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = "Bearer";
        Response.Headers.CacheControl = "no-store";
        return base.HandleChallengeAsync(properties);
    }

    /// <summary>The staff session of a principal. Principals of every other scheme have none.</summary>
    public static StaffAccess? Access(ClaimsPrincipal? user) => (user?.Identity as StaffIdentity)?.Access;

    // Carries the session itself instead of claims, so nothing about it can be mistaken for an app account.
    private sealed class StaffIdentity(StaffAccess access) : ClaimsIdentity(SchemeName)
    {
        public StaffAccess Access { get; } = access;
    }
}
