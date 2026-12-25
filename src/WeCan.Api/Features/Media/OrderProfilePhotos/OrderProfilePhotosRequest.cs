namespace WeCan.Api.Features.Media.OrderProfilePhotos;

/// <summary>The new order of the caller's photos.</summary>
/// <param name="PhotoIds">Every photo that has a place, each exactly once, the main one first.</param>
public sealed record OrderProfilePhotosRequest(IReadOnlyList<Guid>? PhotoIds);
