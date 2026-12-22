using FamilyGuard.Api;
using FamilyGuard.Api.Middleware;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.Options;
using FamilyGuard.Application.Services;
using FamilyGuard.Infrastructure;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

var environment = builder.Environment;
var configuration = builder.Configuration;

// Options
builder.Services.Configure<AuthOptions>(configuration.GetSection(AuthOptions.SectionName));
builder.Services.Configure<FamilyGuard.Application.Options.DeviceOptions>(configuration.GetSection(FamilyGuard.Application.Options.DeviceOptions.SectionName));

// Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ISessionSigningService, SessionSigningService>();
builder.Services.AddScoped<IDeviceService, DeviceService>();
builder.Services.AddScoped<IPolicyService, PolicyService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<ICommandService, CommandService>();
builder.Services.AddScoped<IReportService, ReportService>();
// IIdempotencyRegistry / IConnectionRegistry 由 AddInfrastructure 按是否配置 Redis
// 决定使用 Redis 实现（多实例）还是内存实现（单实例），此处不要重复注册。
builder.Services.AddInfrastructure(configuration);
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddHostedService<FamilyGuard.Api.HostedServices.PresenceRefreshService>();

// JWT authentication (deferred options binding so test config overrides are honored)
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthOptions>>((options, authAccessor) =>
    {
        var auth = authAccessor.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(auth.JwtSigningKey)),
            ValidIssuer = auth.Issuer,
            ValidAudience = auth.Audience,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = "sub"
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(FamilyGuard.Api.Authorization.Policies.ParentOnly, policy =>
        policy.RequireClaim("role", FamilyGuard.Domain.Entities.Roles.Parent));
    options.AddPolicy(FamilyGuard.Api.Authorization.Policies.TotpVerified, policy =>
        policy.RequireClaim("totp", "true"));
});

// CORS
var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        else
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseMiddleware<ExceptionMiddleware>();
app.UseForwardedHeaders();
app.UseHsts();
app.UseHttpsRedirection();
app.UseCors();
app.UseWebSockets();
app.Use(async (context, next) =>
{
    if (context.Request.Path == "/v1/ws")
    {
        await WebSocketEndpoint.HandleAsync(context);
        return;
    }
    await next();
});
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok(new { service = "FamilyGuard.Api", environment = environment.EnvironmentName, status = "running" }));
app.MapGet("/health", () => Results.Ok(new { status = "healthy", utc = DateTimeOffset.UtcNow }));
app.MapHealthChecks("/healthz");

app.MapGet("/openapi.yaml", () =>
{
    var path = Path.Combine(AppContext.BaseDirectory, "wwwroot", "openapi.yaml");
    return File.Exists(path)
        ? Results.File(path, "application/yaml")
        : Results.NotFound("OpenAPI contract not found in build output.");
});

app.MapControllers();

// 多实例部署：订阅 Redis 频道，接收其它实例下发的消息并投递给本机持有的连接。
if (app.Services.GetRequiredService<IConnectionRegistry>() is FamilyGuard.Infrastructure.Services.RedisConnectionRegistry redisRegistry)
{
    await redisRegistry.StartAsync(app.Lifetime.ApplicationStopping);
    app.Lifetime.ApplicationStopping.Register(() => _ = redisRegistry.RefreshPresenceCacheAsync(CancellationToken.None));
}

app.Run();

/// <summary>Exposed for WebApplicationFactory in integration tests.</summary>
public partial class Program;
