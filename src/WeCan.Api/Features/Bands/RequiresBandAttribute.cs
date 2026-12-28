using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace WeCan.Api.Features.Bands;

/// <summary>Answers 404 while fitness bands are switched off, as if the route did not exist.</summary>
/// <remarks>
/// The services of bands are registered only when they are on. The filter runs after authorization and before the
/// controller is created, so those services are never resolved without them.
/// </remarks>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class RequiresBandAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.HttpContext.RequestServices.GetRequiredService<BandSwitch>().IsOn)
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
