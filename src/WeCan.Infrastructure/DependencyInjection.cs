using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using WeCan.Application.Failures;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Cleanup;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Registration.GetRegistrationProgress;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Application.Features.Registration.SaveRegistrationConsents;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Failures;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Registration.Cleanup;
using WeCan.Infrastructure.Features.Registration.RateLimiting;
using WeCan.Infrastructure.Features.Registration.CompleteRegistration;
using WeCan.Infrastructure.Features.Registration.ResendRegistrationOtp;
using WeCan.Infrastructure.Features.Registration.SaveRegistrationConsents;
using WeCan.Infrastructure.Features.Registration.StartRegistration;
using WeCan.Infrastructure.Features.Registration.VerifyRegistrationOtp;
using WeCan.Infrastructure.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Identity;

namespace WeCan.Infrastructure;

public static class DependencyInjection
{
    internal const string RegistrationDatabase = "registration";
    internal const string AccountsDatabase = "accounts";
    internal const string CleanupDatabase = "cleanup";
    internal const string LimitsDatabase = "limits";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString,
        string? passwordBlocklistPath = null)
    {
        var options = SecureConnectionString(connectionString);
        services.AddSingleton(_ => NpgsqlDataSource.Create(options));
        services.AddDbContext<AccountStore>((provider, builder) => builder
            .UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>())
            // The API's exception handler logs each failure once, without its message. These events would log the
            // same failure again with its message, and also fire for failures that are handled, such as a taken
            // username, so they are kept at Debug.
            .ConfigureWarnings(warnings => warnings.Log(
                (RelationalEventId.CommandError, LogLevel.Debug),
                (RelationalEventId.ConnectionError, LogLevel.Debug),
                (RelationalEventId.TransactionError, LogLevel.Debug),
                (CoreEventId.SaveChangesFailed, LogLevel.Debug),
                (CoreEventId.QueryIterationFailed, LogLevel.Debug),
                (CoreEventId.OptimisticConcurrencyException, LogLevel.Debug))));
        services.AddSingleton<IFailureClassifier, PostgresFailureClassifier>();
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
            services.AddSingleton<UnavailableVerificationCodeSender>();
            services.AddSingleton<IVerificationCodeSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
            services.AddSingleton<IWelcomeEmailSender>(provider =>
                provider.GetRequiredService<UnavailableVerificationCodeSender>());
        }
        else
        {
            if (string.IsNullOrWhiteSpace(resendFrom))
            {
                throw new InvalidOperationException("Configure Resend:From when Resend:ApiKey is set.");
            }

            services.AddSingleton(new ResendOptions(resendApiKey, resendFrom));
            services.AddSingleton(provider => new ResendVerificationCodeSender(
                new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }),
                provider.GetRequiredService<ResendOptions>(),
                provider.GetRequiredService<ILogger<ResendVerificationCodeSender>>()));
            services.AddSingleton<IVerificationCodeSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
            services.AddSingleton<IWelcomeEmailSender>(provider =>
                provider.GetRequiredService<ResendVerificationCodeSender>());
        }

        services.AddScoped<IRegistrationTokens, PostgresRegistrationTokens>();
        services.AddScoped<IRegistrationConsents, PostgresRegistrationConsents>();
        services.AddScoped<IRegistrationProfiles, PostgresRegistrationProfiles>();
        services.AddScoped<IRegistrationProgressReader, PostgresRegistrationProfiles>();
        services.AddScoped<IRegistrationIdempotency, PostgresRegistrationIdempotency>();
        services.AddScoped<IRegistrationResends, PostgresRegistrationResends>();
        services.AddScoped<IRegistrationVerifications, PostgresRegistrationVerifications>();
        return services.AddScoped<IRegistrationDrafts, PostgresRegistrationDrafts>();
    }

    /// <summary>
    /// Registers registration completion with its own database role, the only role that may create accounts. It may
    /// read and remove finished drafts and insert accounts, profiles and consent history.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the account-creation database role.</param>
    public static IServiceCollection AddAccountCreation(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(AccountsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        return services.AddScoped<IRegistrationCompletions, PostgresRegistrationCompletions>();
    }

    /// <summary>
    /// Registers registration cleanup with its own database role, which may only delete expired registration records
    /// and old security events.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the cleanup database role.</param>
    public static IServiceCollection AddRegistrationCleanup(this IServiceCollection services, string connectionString)
    {
        // One pass needs one connection. A small pool keeps the job from competing with requests.
        var options = new NpgsqlConnectionStringBuilder(SecureConnectionString(connectionString)) { MaxPoolSize = 2 };
        services.AddKeyedSingleton(CleanupDatabase, (_, _) => NpgsqlDataSource.Create(options.ConnectionString));
        return services.AddScoped<IRegistrationCleanup, PostgresRegistrationCleanup>();
    }

    /// <summary>
    /// Registers the rate limits shared by all API servers, with their own database role that can only count
    /// requests. Requires the registration services for the keyed verifier.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">Connection string for the limits database role.</param>
    public static IServiceCollection AddSharedRateLimits(this IServiceCollection services, string connectionString)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(LimitsDatabase, (_, _) => NpgsqlDataSource.Create(options));
        return services.AddScoped<ISharedRateLimits, PostgresSharedRateLimits>();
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
