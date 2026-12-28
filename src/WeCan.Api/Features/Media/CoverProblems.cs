using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Uploads;

namespace WeCan.Api.Features.Media;

/// <summary>Answers a new cover, the same way for an event, a community and a place.</summary>
internal static class CoverProblems
{
    /// <summary>204 for a cover that waits for its check, otherwise why there is none.</summary>
    public static IActionResult Answer(this ControllerBase controller, CoverResult result) => result switch
    {
        CoverResult.Added => controller.NoContent(),
        CoverResult.Refused refused => controller.Answer(refused.Reason),
        CoverResult.NotStored notStored => controller.Answer(notStored.Reason),
        _ => throw new InvalidOperationException("Unexpected cover outcome.")
    };

    /// <summary>Why a file could not be used or stored.</summary>
    public static IActionResult Answer(this ControllerBase controller, PhotoUploadResult result) => result switch
    {
        PhotoUploadResult.NotReadable => Coded(controller, StatusCodes.Status400BadRequest, "photo_not_readable"),
        PhotoUploadResult.TooSmall => Coded(controller, StatusCodes.Status400BadRequest, "photo_too_small"),
        PhotoUploadResult.TooLarge => Coded(controller, StatusCodes.Status413PayloadTooLarge, "photo_too_large"),
        PhotoUploadResult.LimitReached limit => DiscoveryProblems.LimitReached(controller, limit.RetryAfter),
        PhotoUploadResult.Unavailable => Coded(controller, StatusCodes.Status503ServiceUnavailable, "photos_unavailable"),
        _ => throw new InvalidOperationException("Unexpected upload outcome.")
    };

    private static ObjectResult Coded(ControllerBase controller, int status, string code) =>
        DiscoveryProblems.Coded(controller, status, code);
}
