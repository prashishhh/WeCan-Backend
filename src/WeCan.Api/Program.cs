using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.OpenApi;
using WeCan.Api;
using WeCan.Api.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.ResendRegistrationOtp;
using WeCan.Application.Features.Registration.StartRegistration;
using WeCan.Application.Features.Registration.VerifyRegistrationOtp;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
    // Report malformed input without echoing field values or parser messages.
    options.InvalidModelStateResponseFactory = context => new ObjectResult(context.HttpContext.RequestServices
        .GetRequiredService<ProblemDetailsFactory>().CreateProblemDetails(context.HttpContext, StatusCodes.Status400BadRequest))
    {
        StatusCode = StatusCodes.Status400BadRequest,
        ContentTypes = { "application/problem+json" }
    });
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("WeCan")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCan."),
    builder.Configuration["Identity:PasswordBlocklistPath"]);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentCaller, HttpCurrentCaller>();
builder.Services.AddScoped<GetCurrentUserHandler>();
builder.Services.AddSingleton(TimeProvider.System);
var resendApiKey = builder.Configuration["Resend:ApiKey"];
if (builder.Environment.IsProduction() && !string.IsNullOrWhiteSpace(resendApiKey))
{
    throw new InvalidOperationException("Resend is for development only. Production email uses Amazon SES.");
}

builder.Services.AddRegistration(builder.Configuration.GetConnectionString("WeCanRegistration")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCanRegistration."),
    builder.Configuration["Registration:VerificationKey"], resendApiKey, builder.Configuration["Resend:From"]);
builder.Services.AddScoped<IdempotentSends>();
builder.Services.AddScoped<StartRegistrationHandler>();
builder.Services.AddScoped<VerifyRegistrationOtpHandler>();
builder.Services.AddScoped<ResendRegistrationOtpHandler>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimits.RegistrationSend, context => PerClientAddress(context,
        RateLimits.RegistrationSendPerHour));
    options.AddPolicy(RateLimits.RegistrationVerify, context => PerClientAddress(context,
        RateLimits.RegistrationVerifyPerHour));
    options.OnRejected = async (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        await context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>()
            .WriteAsync(new ProblemDetailsContext { HttpContext = context.HttpContext });
    };
});
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    var problem = context.ProblemDetails;
    problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    problem.Extensions["code"] = problem.Status switch
    {
        400 => "invalid_input",
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not_found",
        409 => "conflict",
        429 => "rate_limited",
        503 => "delivery_unavailable",
        >= 500 => "server_error",
        _ => "request_error"
    };
});
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Components ??= new OpenApiComponents();
    document.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
    {
        ["Bearer"] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" }
    };
    document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference("Bearer", document)] = [] }];
    return Task.CompletedTask;
}).AddOperationTransformer((operation, context, _) =>
{
    if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
    {
        operation.Security = [];
    }

    return Task.CompletedTask;
}));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = builder.Configuration["Authentication:Authority"];
        options.Audience = builder.Configuration["Authentication:Audience"];
        options.TokenValidationParameters.ValidTypes = ["at+jwt", "application/at+jwt"];
        options.MapInboundClaims = false;
        options.IncludeErrorDetails = false;
    });
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Validate(options => Uri.TryCreate(options.Authority, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo)
        && !string.IsNullOrWhiteSpace(options.Audience),
        "Configure an HTTPS Authentication:Authority and Authentication:Audience.")
    .ValidateOnStart();
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.ReadOwnProfile, policy => policy.RequireAuthenticatedUser()
        .RequireAssertion(context => context.User.FindAll("scope")
            .Any(claim => claim.Value.Split(' ').Contains(Policies.ReadOwnProfile, StringComparer.Ordinal))))
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();
app.Run();

// Fixed hourly window per client address. Configure trusted forwarded headers before running behind a proxy.
static RateLimitPartition<string> PerClientAddress(HttpContext context, int permitsPerHour) =>
    RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitsPerHour,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0
        });

public partial class Program;
