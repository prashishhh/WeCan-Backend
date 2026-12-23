using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Features.Registration.StartRegistration;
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
    /// Registers registration start with its own database role, which may only write drafts, challenges and sends.
    /// </summary>
    public static IServiceCollection AddRegistration(this IServiceCollection services, string connectionString,
        string? verificationKey)
    {
        var options = SecureConnectionString(connectionString);
        services.AddKeyedSingleton(RegistrationDatabase, (_, _) => NpgsqlDataSource.Create(options));
        services.AddSingleton(new VerificationKey(verificationKey));
        services.AddSingleton<IVerificationHasher, HmacVerificationHasher>();
        services.AddSingleton<IVerificationCodeSender, UnavailableVerificationCodeSender>();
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
