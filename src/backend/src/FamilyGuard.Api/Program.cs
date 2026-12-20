using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

// Configuration
var environment = builder.Environment;
var configuration = builder.Configuration;

// Services
builder.Services.AddControllers();
builder.Services.AddHealthChecks();

// CORS (parent console / web admin origins configured per environment)
var allowedOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0) policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
        else policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();

// Security pipeline
app.UseHsts();
app.UseHttpsRedirection();
app.UseCors();

// Endpoints
app.MapGet("/", () => Results.Ok(new
{
    service = "FamilyGuard.Api",
    environment = environment.EnvironmentName,
    status = "running"
}));

app.MapGet("/health", () => Results.Ok(new { status = "healthy", utc = DateTimeOffset.UtcNow }));
app.MapHealthChecks("/healthz");

// Authoritative OpenAPI contract, copied from contracts/openapi.yaml at build time.
app.MapGet("/openapi.yaml", () =>
{
    var path = Path.Combine(AppContext.BaseDirectory, "wwwroot", "openapi.yaml");
    return File.Exists(path)
        ? Results.File(path, "application/yaml")
        : Results.NotFound("OpenAPI contract not found in build output.");
});

app.Run();
