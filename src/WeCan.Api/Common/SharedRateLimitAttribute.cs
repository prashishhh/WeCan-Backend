using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using WeCan.Application.RateLimiting;

namespace WeCan.Api.Common;

/// <summary>
/// Applies rate limits shared by every API server, on top of the per-server limits. It runs before model
/// validation, so malformed requests count too.
/// </summary>
/// <remarks>
/// The client address comes from the connection after the forwarded-headers middleware, which trusts only the
/// configured proxies. With <see cref="PerInstallation"/>, a well-formed <c>X-Installation-Id</c> header adds a
/// limit per installation; a malformed one is refused and a missing one adds nothing.
/// </remarks>
[AttributeUsage(AttributeTargets.Method)]
internal sealed partial class SharedRateLimitAttribute(string limit) : Attribute, IFilterFactory, IOrderedFilter
{
    /// <summary>The per-address limit, by its name in <see cref="RateLimits"/>.</summary>
    public string Limit { get; } = limit;

    /// <summary>Adds the per-installation start limit.</summary>
    public bool PerInstallation { get; init; }

    public bool IsReusable => true;

    // Before the model-state filter (-2000), so invalid requests are counted as well.
    public int Order => -3000;

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) => new Filter(
        Limit switch
        {
            nameof(RateLimits.SharedSendsPerAddress) => RateLimits.SharedSendsPerAddress,
            nameof(RateLimits.SharedVerifiesPerAddress) => RateLimits.SharedVerifiesPerAddress,
            nameof(RateLimits.SharedPasswordResetSendsPerAddress) => RateLimits.SharedPasswordResetSendsPerAddress,
            nameof(RateLimits.SharedPasswordResetVerifiesPerAddress) => RateLimits.SharedPasswordResetVerifiesPerAddress,
            _ => throw new InvalidOperationException("Unknown shared limit.")
        },
        PerInstallation);

    private sealed partial class Filter(SharedLimit perAddress, bool perInstallation) : IAsyncActionFilter
    {
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var http = context.HttpContext;
            var limits = http.RequestServices.GetRequiredService<ISharedRateLimits>();
            string? installation = null;
            if (perInstallation && http.Request.Headers.TryGetValue(RateLimits.InstallationHeader, out var values))
            {
                if (values.Count != 1 || !Guid.TryParseExact(values[0], "D", out var id) || id == Guid.Empty)
                {
                    context.Result = Problem(http, StatusCodes.Status400BadRequest);
                    return;
                }

                installation = id.ToString("D");
            }

            var address = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var wait = await limits.TryAcquireAsync(perAddress, address, http.RequestAborted);
            var limited = perAddress.Name;
            if (wait is null && installation is not null)
            {
                wait = await limits.TryAcquireAsync(RateLimits.SharedStartsPerInstallation, installation,
                    http.RequestAborted);
                limited = RateLimits.SharedStartsPerInstallation.Name;
            }

            if (wait is { } retryAfter)
            {
                LogLimited(http.RequestServices.GetRequiredService<ILogger<SharedRateLimitAttribute>>(), limited);
                http.Response.Headers.RetryAfter =
                    Math.Max(1, Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                context.Result = Problem(http, StatusCodes.Status429TooManyRequests);
                return;
            }

            await next();
        }

        private static ObjectResult Problem(HttpContext http, int status) => new(http.RequestServices
            .GetRequiredService<ProblemDetailsFactory>().CreateProblemDetails(http, status))
        {
            StatusCode = status,
            ContentTypes = { "application/problem+json" }
        };

        // Only the limit name is logged, never the address or installation id.
        [LoggerMessage(Level = LogLevel.Warning, Message = "Shared rate limit {Limit} reached.")]
        private static partial void LogLimited(ILogger logger, string limit);
    }
}
