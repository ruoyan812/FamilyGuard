using FamilyGuard.Application.DTOs;
using FamilyGuard.Domain.Entities;

namespace FamilyGuard.Application.Abstractions;

public interface ITokenService
{
    TokenPair IssueTokens(Account account, Session session);
    string HashRefreshToken(string token);
    Guid? ValidateAccessToken(string token);
}
