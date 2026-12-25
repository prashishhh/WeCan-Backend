using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Communities.CreateCommunityPost;

/// <summary>Writes a post in a community of the caller.</summary>
public sealed class CreateCommunityPostHandler(FeatureGate gate, PublicTextCheck texts, ICommunityPosts posts, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="clientId">The identifier the app gave the text, the same for every attempt.</param>
    /// <param name="input">What the person wrote.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(Guid communityId, Guid clientId, string? input,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        if (clientId == Guid.Empty)
        {
            return new Outcome<Guid>.Refused(new Refusal.Invalid("clientPostId"));
        }

        if (PlainText.TryClean(input, CommunityRules.PostMaxLength) is not { } text)
        {
            return new Outcome<Guid>.Refused(new Refusal.Invalid("text"));
        }

        return await texts.FindBannedWordAsync("text", text, cancellationToken) is { } banned
            ? new Outcome<Guid>.Refused(banned)
            : await posts.CreateAsync(entry.UserId, communityId, clientId, text, clock.GetUtcNow(), cancellationToken);
    }
}
