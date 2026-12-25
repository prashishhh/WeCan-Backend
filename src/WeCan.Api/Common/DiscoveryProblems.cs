using System.Globalization;
using Microsoft.AspNetCore.Mvc;

namespace WeCan.Api.Common;

/// <summary>Error answers shared by the routes of Discovery and its features.</summary>
internal static class DiscoveryProblems
{
    /// <summary>The account is not active, has no birth date or is under 18. The answer does not say which.</summary>
    public static ObjectResult NotAvailable(ControllerBase controller) =>
        Coded(controller, StatusCodes.Status403Forbidden, "discovery_not_available");

    /// <summary>Required fields are empty. The app opens the first one named in <c>missing</c>.</summary>
    public static ObjectResult Incomplete(ControllerBase controller, IReadOnlyList<string> missing) =>
        Coded(controller, StatusCodes.Status409Conflict, "profile_incomplete", ("missing", missing));

    /// <summary>A person used up a limit of their own. The header says when the next attempt is accepted.</summary>
    public static ObjectResult LimitReached(ControllerBase controller, TimeSpan retryAfter)
    {
        controller.Response.Headers.RetryAfter =
            Math.Max(1, (long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        return Coded(controller, StatusCodes.Status429TooManyRequests, "rate_limited");
    }

    /// <summary>Problem Details with a stable code, and further members when the app needs them.</summary>
    public static ObjectResult Coded(ControllerBase controller, int status, string code,
        params (string Name, object Value)[] more)
    {
        // The shared factory already supplies a generic code. It is replaced after creation to avoid a duplicate key.
        var problem = controller.ProblemDetailsFactory.CreateProblemDetails(controller.HttpContext, status);
        problem.Extensions["code"] = code;
        foreach (var (name, value) in more)
        {
            problem.Extensions[name] = value;
        }

        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
