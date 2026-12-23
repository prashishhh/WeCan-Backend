namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>Keyed one-way verifiers. The key stays in Infrastructure and never reaches the database.</summary>
public interface IVerificationHasher
{
    byte[] DestinationKey(string lookupKey);
    byte[] CodeVerifier(Guid challengeId, string code);
}
