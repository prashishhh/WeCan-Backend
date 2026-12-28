using Microsoft.AspNetCore.Mvc;
using WeCan.Application.Outcomes;

namespace WeCan.Api.Common;

/// <summary>Answers a refusal of the plans, groups and listings of Discovery, the same way in each of them.</summary>
internal static class RefusalProblems
{
    /// <summary>The answer to an operation that returns something.</summary>
    /// <param name="controller">The controller of the operation.</param>
    /// <param name="outcome">What the operation ended with.</param>
    /// <param name="answer">Builds the answer when it was done.</param>
    public static IActionResult Answer<T>(this ControllerBase controller, Outcome<T> outcome,
        Func<T, IActionResult> answer) => outcome switch
        {
            Outcome<T>.Done done => answer(done.Value),
            Outcome<T>.Refused refused => Refuse(controller, refused.Reason),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };

    /// <summary>204 for an operation that was done, otherwise why not.</summary>
    public static IActionResult Answer(this ControllerBase controller, Refusal? refusal) =>
        refusal is null ? controller.NoContent() : Refuse(controller, refusal);

    private static IActionResult Refuse(ControllerBase controller, Refusal refusal) => refusal switch
    {
        Refusal.Invalid { Field: { } field } =>
            Coded(controller, StatusCodes.Status400BadRequest, "invalid_input", ("field", field)),
        Refusal.Invalid => Coded(controller, StatusCodes.Status400BadRequest, "invalid_input"),
        Refusal.ContactDetails wrong =>
            Coded(controller, StatusCodes.Status400BadRequest, "contact_details_not_allowed", ("field", wrong.Field)),
        Refusal.TextNotAllowed wrong =>
            Coded(controller, StatusCodes.Status400BadRequest, "text_not_allowed", ("field", wrong.Field)),
        Refusal.NotFound => Coded(controller, StatusCodes.Status404NotFound, "not_found"),
        Refusal.RoleRequired => Coded(controller, StatusCodes.Status403Forbidden, "role_required"),
        Refusal.Conflict conflict => Coded(controller, StatusCodes.Status409Conflict, conflict.Code),
        Refusal.Unavailable missing =>
            Coded(controller, StatusCodes.Status503ServiceUnavailable, missing.Code),
        Refusal.Incomplete incomplete => DiscoveryProblems.Incomplete(controller, incomplete.MissingCodes),
        Refusal.LimitReached limit => DiscoveryProblems.LimitReached(controller, limit.RetryAfter),
        Refusal.NotEligible => DiscoveryProblems.NotAvailable(controller),
        Refusal.Forbidden => controller.Forbid(),
        _ => throw new InvalidOperationException("Unexpected refusal.")
    };

    private static ObjectResult Coded(ControllerBase controller, int status, string code,
        params (string Name, object Value)[] more) => DiscoveryProblems.Coded(controller, status, code, more);
}
