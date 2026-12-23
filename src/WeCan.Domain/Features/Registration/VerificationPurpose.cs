namespace WeCan.Domain.Features.Registration;

// Values match verification_challenges.purpose in migration 003.
public enum VerificationPurpose : short
{
    Registration = 1,
    Recovery = 2,
    ContactChange = 3
}
