using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface IAuthService
{
    Task<TotpEnrollResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<TokenPair> VerifyTotpAsync(TotpVerifyRequest request, CancellationToken ct = default);
    Task<TokenPair> ConfirmTotpBindAsync(TotpBindConfirmRequest request, CancellationToken ct = default);
    Task<TotpEnrollResponse> RecoverPasswordAsync(PasswordRecoverRequest request, CancellationToken ct = default);
    Task<TokenPair> RefreshAsync(RefreshRequest request, CancellationToken ct = default);
    Task RevokeAsync(Guid sessionId, CancellationToken ct = default);
    Task<AccountDto> GetMeAsync(Guid accountId, CancellationToken ct = default);
}
