namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>Keyed one-way verifiers. The key stays in Infrastructure and never reaches the database.</summary>
public interface IVerificationHasher
{
    /// <summary>Returns the verifier used to count sends to a destination without storing it.</summary>
    byte[] DestinationKey(string lookupKey);

    /// <summary>Returns the verifier stored in place of a code, bound to its challenge.</summary>
    byte[] CodeVerifier(Guid challengeId, string code);
}
