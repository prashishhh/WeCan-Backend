using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.Decisions;

namespace WeCan.Api.Features.Moderation;

/// <summary>The answer to a decision of staff, which every deciding route shares.</summary>
internal static class DecisionProblems
{
    /// <summary>Maps the outcome of a decision to its answer.</summary>
    public static IActionResult Answer(ControllerBase controller, DecisionResult result) => result switch
    {
        DecisionResult.Decided => controller.NoContent(),
        DecisionResult.Invalid invalid => StaffProblems.Invalid(controller, invalid.Field),
        DecisionResult.NotFound =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status404NotFound, "not_found"),
        DecisionResult.ConflictOfInterest => ConflictOfInterest(controller),
        DecisionResult.CaseChanged =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "case_changed"),
        DecisionResult.AlreadyRestricted =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "already_restricted"),
        DecisionResult.AlreadyRequired =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "already_required"),
        DecisionResult.NotRestricted =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "not_restricted"),
        DecisionResult.MainPhotoNeedsFace =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "main_photo_needs_face"),
        DecisionResult.PlaceUndecided =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "place_needs_decision"),
        DecisionResult.OtherPersonNeeded =>
            DiscoveryProblems.Coded(controller, StatusCodes.Status409Conflict, "other_person_needed"),
        DecisionResult.ConfirmationRequired => StaffProblems.ConfirmationRequired(controller),
        DecisionResult.Forbidden => controller.Forbid(StaffAuthentication.SchemeName),
        _ => throw new InvalidOperationException("Unexpected decision outcome.")
    };

    /// <summary>Somebody else on the team has to handle this person.</summary>
    public static ObjectResult ConflictOfInterest(ControllerBase controller) =>
        DiscoveryProblems.Coded(controller, StatusCodes.Status403Forbidden, "conflict_of_interest");
}
