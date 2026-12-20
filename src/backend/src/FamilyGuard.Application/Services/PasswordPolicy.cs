using FamilyGuard.Application.Exceptions;

namespace FamilyGuard.Application.Services;

/// <summary>
/// 家长强密码策略：至少 12 位，含大写、小写、数字、符号。
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;

    public static void Validate(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            throw new ValidationException($"密码至少 {MinLength} 位。");
        if (!password.Any(char.IsUpper))
            throw new ValidationException("密码须包含大写字母。");
        if (!password.Any(char.IsLower))
            throw new ValidationException("密码须包含小写字母。");
        if (!password.Any(char.IsDigit))
            throw new ValidationException("密码须包含数字。");
        if (!password.Any(c => !char.IsLetterOrDigit(c)))
            throw new ValidationException("密码须包含符号。");
    }
}
