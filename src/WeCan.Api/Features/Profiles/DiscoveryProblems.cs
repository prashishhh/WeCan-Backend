using Microsoft.AspNetCore.Mvc;

namespace WeCan.Api.Features.Profiles;

/// <summary>Error answers shared by the Discovery profile routes.</summary>
internal static class DiscoveryProblems
{
    /// <summary>The account is not active, has no birth date or is under 18. The answer does not say which.</summary>
    public static ObjectResult NotAvailable(ControllerBase controller) =>
        Coded(controller, StatusCodes.Status403Forbidden, "discovery_not_available");

    /// <summary>Required fields are empty. The app opens the first one named in <c>missing</c>.</summary>
    public static ObjectResult Incomplete(ControllerBase controller, IReadOnlyList<string> missing)
    {
        var problem = Coded(controller, StatusCodes.Status409Conflict, "profile_incomplete");
        ((ProblemDetails)problem.Value!).Extensions["missing"] = missing;
        return problem;
    }

    /// <summary>Problem Details with a stable code.</summary>
    public static ObjectResult Coded(ControllerBase controller, int status, string code)
    {
        // The shared factory already supplies a generic code. It is replaced after creation to avoid a duplicate key.
        var problem = controller.ProblemDetailsFactory.CreateProblemDetails(controller.HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
