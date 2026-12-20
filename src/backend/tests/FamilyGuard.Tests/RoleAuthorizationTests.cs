using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using FamilyGuard.Application.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class RoleAuthorizationTests : IClassFixture<RoleAuthorizationTests.Factory>
{
    private readonly Factory _factory;

    public RoleAuthorizationTests(Factory factory) => _factory = factory;

    [Fact]
    public async Task ReportsUsage_NoToken_Returns401()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/v1/reports/usage?from=2026-01-01&to=2026-01-02");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ReportsUsage_ChildToken_Returns403()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _factory.MakeToken("child", totp: true));
        var response = await client.GetAsync("/v1/reports/usage?from=2026-01-01&to=2026-01-02");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReportsUsage_ParentTokenWithoutTotp_Returns403()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _factory.MakeToken("parent", totp: false));
        var response = await client.GetAsync("/v1/reports/usage?from=2026-01-01&to=2026-01-02");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReportsUsage_ParentTokenWithTotp_Returns200()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _factory.MakeToken("parent", totp: true));
        var response = await client.GetAsync("/v1/reports/usage?from=2026-01-01&to=2026-01-02");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PoliciesGlobal_ChildToken_Returns403()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _factory.MakeToken("child", totp: true));
        var response = await client.GetAsync("/v1/policies/global");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    public sealed class Factory : WebApplicationFactory<Program>
    {
        private readonly byte[] _key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:JwtSigningKey"] = Convert.ToBase64String(_key),
                    ["Auth:MasterKey"] = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray()),
                    ["Auth:Issuer"] = "FamilyGuard",
                    ["Auth:Audience"] = "FamilyGuard.Clients",
                    ["ConnectionStrings:Postgres"] = ""
                });
            });
            builder.ConfigureServices(services =>
            {
                // Force in-memory DB in test environment
                services.Configure<AuthOptions>(o =>
                {
                    o.JwtSigningKey = Convert.ToBase64String(_key);
                    o.Issuer = "FamilyGuard";
                    o.Audience = "FamilyGuard.Clients";
                });
            });
            builder.UseEnvironment("Testing");
        }

        public string MakeToken(string role, bool totp)
        {
            var now = DateTimeOffset.UtcNow;
            var key = new SymmetricSecurityKey(_key);
            var claims = new[]
            {
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim("role", role),
                new Claim("totp", totp ? "true" : "false"),
                new Claim(JwtRegisteredClaimNames.Iat, now.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
            };
            var token = new JwtSecurityToken("FamilyGuard", "FamilyGuard.Clients", claims,
                now.UtcDateTime, now.AddMinutes(15).UtcDateTime,
                new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
