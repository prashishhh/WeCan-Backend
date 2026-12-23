using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.GetRegistrationProgress;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Registration.ResendRegistrationOtp;
using WeCan.Infrastructure.Features.Registration.StartRegistration;
using WeCan.Infrastructure.Features.Registration.VerifyRegistrationOtp;
using WeCan.Infrastructure.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure;

public static class DependencyInjection
{
    internal const string RegistrationDatabase = "registration";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString,
        string? passwordBlocklistPath = null)
    {
        var options = SecureConnectionString(connectionString);
        services.AddSingleton(_ => NpgsqlDataSource.Create(options));
        services.AddDbContext<AccountStore>((provider, builder) =>
            builder.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>()));
        services.AddScoped<IUserValidator<Account>, AccountValidator>();
        services.AddIdentityCore<Account>(identity =>
        {
            identity.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789._";
            identity.Password.RequiredLength = 15;
            identity.Password.RequireDigit = false;
            identity.Password.RequireLowercase = false;
            identity.Password.RequireUppercase = false;
            identity.Password.RequireNonAlphanumeric = false;
        }).AddPasswordValidator<PasswordLengthValidator>()
            .AddEntityFrameworkStores<AccountStore>();
        services.AddSingleton<IPasswordValidator<Account>>(new PasswordBlocklist(passwordBlocklistPath));
        return services.AddScoped<IUserReader, PostgresUserReader>();
    }

    /// <summary>
    /// Registers the registration stores with their own database role, limited to drafts, challenges, sends,
    /// registration tokens and idempotency records, plus email and username availability checks.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the registration database role.</param>
    /// <param name="verificationKey">Base64 key of at least 32 bytes for keyed verifiers.</param>
    /// <param name="resendApiKey">Resend API key. When absent, no email is sent and delivery reports unavailable.</param>
    /// <param name="resendFrom">Sender address for Resend. Required when an API key is set.</param>
    public static IServiceCollection AddRegistration(this IServiceCollection services, string connectionString,
        string? verificationKey, string? resendApiKey = null, string? resendFrom = null)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(RegistrationDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton(new VerificationKey(verificationKey));
        services.AddSingleton<IVerificationHasher, HmacVerificationHasher>();
        if (string.IsNullOrWhiteSpace(resendApiKey))
        {
            services.AddSingleton<IVerificationCodeSender, UnavailableVerificationCodeSender>();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(resendFrom))
            {
                throw new InvalidOperationException("Configure Resend:From when Resend:ApiKey is set.");
            }

            services.AddSingleton(new ResendOptions(resendApiKey, resendFrom));
            services.AddSingleton<IVerificationCodeSender>(provider => new ResendVerificationCodeSender(
                new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
                provider.GetRequiredService<ResendOptions>(),
                provider.GetRequiredService<ILogger<ResendVerificationCodeSender>>()));
        }

        services.AddScoped<IRegistrationTokens, PostgresRegistrationTokens>();
        services.AddScoped<IRegistrationProfiles, PostgresRegistrationProfiles>();
        services.AddScoped<IRegistrationProgressReader, PostgresRegistrationProfiles>();
        services.AddScoped<IRegistrationIdempotency, PostgresRegistrationIdempotency>();
        services.AddScoped<IRegistrationResends, PostgresRegistrationResends>();
        services.AddScoped<IRegistrationVerifications, PostgresRegistrationVerifications>();
        return services.AddScoped<IRegistrationDrafts, PostgresRegistrationDrafts>();
    }

    private static string SecureConnectionString(string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var options = new NpgsqlConnectionStringBuilder(connectionString);
        if (options.Host?.StartsWith('/') != true)
        {
            options.SslMode = SslMode.VerifyFull;
        }

        options.IncludeErrorDetail = false;
        options.LogParameters = false;
        return options.ConnectionString;
    }
}
