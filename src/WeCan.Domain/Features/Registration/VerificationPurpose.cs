namespace WeCan.Domain.Features.Registration;

/// <summary>Why a code was issued. Values match <c>verification_challenges.purpose</c> in migration 003.</summary>
public enum VerificationPurpose : short
{
    Registration = 1,
    Recovery = 2,
    ContactChange = 3
}
