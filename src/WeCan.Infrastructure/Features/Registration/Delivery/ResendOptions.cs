namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>Resend settings. The API key comes from the environment, never from source control.</summary>
internal sealed record ResendOptions(string ApiKey, string From);
