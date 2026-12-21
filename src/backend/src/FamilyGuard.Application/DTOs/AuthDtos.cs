namespace FamilyGuard.Application.DTOs;

public sealed record RegisterRequest(string Email, string Password);

public sealed record LoginRequest(string Email, string Password);

public sealed record LoginResult(
    string Status,
    TokenPair? Tokens,
    TotpEnrollResponse? Enroll,
    string? ChallengeId);

public sealed record TokenPair(string AccessToken, string RefreshToken, int ExpiresIn);

public sealed record TotpEnrollResponse(
    string Secret,
    string OtpauthUri,
    IReadOnlyList<string> RecoveryCodes,
    string? ChallengeId = null);

public sealed record TotpVerifyRequest(string ChallengeId, string Code);

public sealed record TotpBindConfirmRequest(string ChallengeId, string Code);

public sealed record PasswordRecoverRequest(string Email, string TotpCode, string NewPassword);

public sealed record RefreshRequest(string RefreshToken);

public sealed record AccountDto(
    Guid Id,
    string Email,
    bool TotpEnabled,
    string Role,
    DateTimeOffset CreatedAt);
