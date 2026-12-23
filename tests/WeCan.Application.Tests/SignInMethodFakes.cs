using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Tests;

/// <summary>In-memory stand-ins for the sign-in method ports.</summary>
internal static class SignInMethodFakes
{
    public sealed class Offers : IProviderLinkOffers
    {
        public List<NewLinkOffer> Created { get; } = [];

        public Task CreateAsync(NewLinkOffer offer, CancellationToken cancellationToken)
        {
            Created.Add(offer);
            return Task.CompletedTask;
        }
    }

    public sealed class Links(LinkOfferOutcome? accept = null, UnlinkOutcome? unlink = null,
        AccountSignInMethods? methods = null) : IProviderLinks
    {
        public List<(Guid User, byte[] Verifier, byte[] Binding)> Accepted { get; } = [];

        public List<(Guid User, Guid Session, ExternalProvider Provider, DateTimeOffset Since)> Unlinked { get; } = [];

        public Task<LinkOfferOutcome> AcceptOfferAsync(Guid userId, byte[] offerVerifier, byte[] requestBinding,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Accepted.Add((userId, offerVerifier, requestBinding));
            return Task.FromResult(accept ?? new LinkOfferOutcome.NotLinked());
        }

        public Task<AccountSignInMethods?> ListAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(methods);

        public Task<UnlinkOutcome> UnlinkAsync(Guid userId, Guid sessionId, ExternalProvider provider,
            DateTimeOffset signedInSince, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Unlinked.Add((userId, sessionId, provider, signedInSince));
            return Task.FromResult(unlink ?? new UnlinkOutcome.NotLinked());
        }
    }

    public sealed class Mail(bool accepted = true) : ISignInMethodEmailSender
    {
        public List<(string Email, string Provider, bool Linked)> Sent { get; } = [];

        public Task<bool> SendSignInMethodChangedAsync(string email, string providerName, bool linked,
            DateTimeOffset changedAt, CancellationToken cancellationToken)
        {
            Sent.Add((email, providerName, linked));
            return Task.FromResult(accepted);
        }
    }

    public static SignInMethodNotices Notices(Mail mail, ILoginEvents events) => new(mail, events);
}
