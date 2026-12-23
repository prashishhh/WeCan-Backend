namespace WeCan.Application.Features.Registration.StartRegistration;

public sealed record StartRegistrationCommand(string? Method, string? Email, string? PhoneNumber);
