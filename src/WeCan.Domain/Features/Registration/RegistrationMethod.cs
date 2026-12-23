namespace WeCan.Domain.Features.Registration;

/// <summary>How a person registers. Values match <c>pending_registrations.method</c> in migration 003.</summary>
public enum RegistrationMethod : short
{
    Email = 1,
    Phone = 2,
    Google = 3,
    Apple = 4
}
