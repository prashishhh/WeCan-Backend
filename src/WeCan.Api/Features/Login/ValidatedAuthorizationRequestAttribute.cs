using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Lets an action run only for an authorization request that the token server has already accepted: a known client,
/// one of its registered return addresses, PKCE S256 and allowed scopes. Anything else gets 404.
/// </summary>
/// <remarks>
/// The token server answers invalid requests itself and passes only valid ones on, so this filter mainly covers a
/// server with the token server switched off, where the route exists but must do nothing. It runs before the
/// controller is created, so the sign-in services it would need are never resolved.
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class ValidatedAuthorizationRequestAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.HttpContext.GetOpenIddictServerRequest() is null)
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
