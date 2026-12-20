using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface IAuthService
{
    Task<TotpEnrollResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<TokenPair> VerifyTotpAsync(TotpVerifyRequest request, CancellationToken ct = default);
    Task<AccountDto> GetMeAsync(Guid accountId, CancellationToken ct = default);
}
