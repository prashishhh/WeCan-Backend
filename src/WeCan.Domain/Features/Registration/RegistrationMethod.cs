namespace WeCan.Domain.Features.Registration;

// Values match pending_registrations.method in migration 003.
public enum RegistrationMethod : short
{
    Email = 1,
    Phone = 2,
    Google = 3,
    Apple = 4
}
