using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using WeCan.Api;
using WeCan.Api.Features.Users.GetCurrentUser;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("WeCan")
    ?? throw new InvalidOperationException("Configure ConnectionStrings:WeCan."),
    builder.Configuration["Identity:PasswordBlocklistPath"]);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentCaller, HttpCurrentCaller>();
builder.Services.AddScoped<GetCurrentUserHandler>();
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
{
    var problem = context.ProblemDetails;
    problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    problem.Extensions["code"] = problem.Status switch
    {
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not_found",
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
app.MapControllers();
app.Run();

public partial class Program;
