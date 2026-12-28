namespace WeCan.Application.Features.Bands.ChangeBandPermission;

/// <summary>A decision about one permission, as the app sent it.</summary>
/// <param name="Type">The code of the permission.</param>
/// <param name="Given">True to give it, false to withdraw it.</param>
/// <param name="DocumentId">The document that the person accepted. Not needed to withdraw.</param>
public sealed record ChangeBandPermissionCommand(string Type, bool? Given, Guid? DocumentId);
