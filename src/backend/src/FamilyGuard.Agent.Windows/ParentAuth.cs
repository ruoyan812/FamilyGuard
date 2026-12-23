using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FamilyGuard.Agent.Windows;

/// <summary>托盘保存的家长登录态；refresh token 以 DPAPI 保护后落盘。</summary>
internal sealed record ParentToken(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    string Email);

internal sealed record AccountInfo(Guid Id, string Email, bool TotpEnabled, string Role, DateTimeOffset CreatedAt);

internal sealed class ParentApiException : Exception
{
    public int Status { get; }
    public string Code { get; }

    public ParentApiException(int status, string code, string message) : base(message)
    {
        Status = status;
        Code = code;
    }
}

/// <summary>极简家长端 HTTP 客户端：登录、读账号、刷新令牌。</summary>
internal sealed class ParentApiClient
{
    private readonly HttpClient _http;

    public string BaseUrl { get; }

    public ParentApiClient(string baseUrl)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient { BaseAddress = new Uri(BaseUrl + "/") };
    }

    public static string DefaultBaseUrl =>
        Environment.GetEnvironmentVariable("FAMILYGUARD_API_BASE") ??
        "https://api-familyguard.812669.xyz/v1";

    public async Task<ParentToken> LoginAsync(string email, string password)
    {
        var response = await _http.PostAsJsonAsync("auth/login", new { email, password });
        var json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) ThrowError(response.StatusCode, json);

        using var doc = JsonDocument.Parse(json);
        var tokens = doc.RootElement.GetProperty("tokens");
        return ParseTokenPair(tokens, email);
    }

    public async Task<AccountInfo> GetMeAsync(string accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var response = await _http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) ThrowError(response.StatusCode, json);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        return new AccountInfo(
            Guid.Parse(root.GetProperty("id").GetString() ?? Guid.Empty.ToString()),
            root.GetProperty("email").GetString() ?? string.Empty,
            root.TryGetProperty("totpEnabled", out var totp) && totp.GetBoolean(),
            root.GetProperty("role").GetString() ?? string.Empty,
            root.TryGetProperty("createdAt", out var created) && created.TryGetDateTimeOffset(out var dto)
                ? dto
                : DateTimeOffset.UtcNow);
    }

    public async Task<ParentToken> RefreshAsync(string refreshToken, string email)
    {
        var response = await _http.PostAsJsonAsync("auth/token/refresh", new { refreshToken });
        var json = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) ThrowError(response.StatusCode, json);

        using var doc = JsonDocument.Parse(json);
        return ParseTokenPair(doc.RootElement, email);
    }

    private static ParentToken ParseTokenPair(JsonElement tokens, string email)
    {
        var access = tokens.GetProperty("accessToken").GetString();
        var refresh = tokens.GetProperty("refreshToken").GetString();
        var expiresIn = tokens.GetProperty("expiresIn").GetInt32();
        if (string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(refresh))
            throw new ParentApiException(500, "BAD_RESPONSE", "登录响应缺少令牌。");

        return new ParentToken(access, refresh, DateTimeOffset.UtcNow.AddSeconds(expiresIn), email);
    }

    private static void ThrowError(HttpStatusCode status, string json)
    {
        var code = "UNAUTHORIZED";
        var message = $"请求失败（HTTP {(int)status}）。";
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String)
                code = c.GetString() ?? code;
            if (doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String)
                message = m.GetString() ?? message;
        }
        catch
        {
            // 非 JSON 响应时保留默认消息。
        }
        throw new ParentApiException((int)status, code, message);
    }
}

/// <summary>用当前用户 DPAPI 保护 parent-token.bin，避免明文 refresh token 落盘。</summary>
internal static class ParentTokenStore
{
    private static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FamilyGuard");
    private static readonly string TokenPath = Path.Combine(DataDir, "parent-token.bin");
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("FamilyGuard.Agent.Windows.ParentToken.v1");

    public static ParentToken? Load()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            var protectedBytes = File.ReadAllBytes(TokenPath);
            var plain = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<ParentToken>(plain);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(ParentToken token)
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            var plain = JsonSerializer.SerializeToUtf8Bytes(token);
            var protectedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(TokenPath, protectedBytes);
        }
        catch
        {
            // 保存失败时仅影响下次自动登录，不影响本次运行。
        }
    }

    public static void Clear()
    {
        try { File.Delete(TokenPath); } catch { }
    }
}
