using System.Security.Cryptography;
using System.Text;
using WeCan.Application.Features.Registration.StartRegistration;

namespace WeCan.Infrastructure.Features.Registration.StartRegistration;

internal sealed class HmacVerificationHasher(VerificationKey key) : IVerificationHasher
{
    public byte[] DestinationKey(string lookupKey) => Hash($"destination:{lookupKey}");

    public byte[] CodeVerifier(Guid challengeId, string code) => Hash($"code:{challengeId:N}:{code}");

    private byte[] Hash(string value) => HMACSHA256.HashData(key.Value.Span, Encoding.UTF8.GetBytes(value));
}
