using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Infrastructure.Features.Users.GetCurrentUser;

namespace WeCan.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        var options = new NpgsqlConnectionStringBuilder(connectionString);
        if (options.Host?.StartsWith('/') != true)
        {
            options.SslMode = SslMode.VerifyFull;
        }

        options.IncludeErrorDetail = false;
        options.LogParameters = false;
        services.AddSingleton(_ => NpgsqlDataSource.Create(options.ConnectionString));
        return services.AddScoped<IUserReader, PostgresUserReader>();
    }
}
