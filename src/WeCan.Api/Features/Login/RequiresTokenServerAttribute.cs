using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Lets an action run only when WeCan's token server is on. Otherwise the route answers 404, as if it did not exist.
/// </summary>
/// <remarks>
/// Device sessions exist only with the token server, so their services are registered only then. The filter runs
/// after authorization and before the controller is created, so those services are never resolved without it.
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class RequiresTokenServerAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.HttpContext.RequestServices.GetRequiredService<AccountTokens>().Issuer is null)
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
