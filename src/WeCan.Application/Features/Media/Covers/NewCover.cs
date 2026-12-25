using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Media.Covers;

/// <summary>A cover that others do not see: it waits for its check or was refused.</summary>
/// <param name="State">Which of the two.</param>
/// <param name="Refusal">Why it was refused, or null while it waits.</param>
/// <param name="Links">Where to open it.</param>
public sealed record NewCover(PhotoState State, PhotoRefusal? Refusal, PhotoLinks Links)
{
    /// <summary>The stable code of the state.</summary>
    public string StateCode => PhotoRules.Code(State);

    /// <summary>The stable code of the refusal, or null.</summary>
    public string? RefusalCode => Refusal is { } refusal ? PhotoRules.Code(refusal) : null;
}
