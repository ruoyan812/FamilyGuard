using FamilyGuard.Application.Exceptions;

namespace FamilyGuard.Application.Services;

/// <summary>
/// 家长密码策略：至少 8 位，数字、字母、特殊字符中至少包含 2 类。
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 8;

    public static void Validate(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength)
            throw new ValidationException($"密码至少 {MinLength} 位。");

        var categories = 0;
        if (password.Any(char.IsLetter)) categories++;
        if (password.Any(char.IsDigit)) categories++;
        if (password.Any(c => !char.IsLetterOrDigit(c))) categories++;
        if (categories < 2)
            throw new ValidationException("密码须包含数字、字母、特殊字符中的至少 2 种。");
    }
}
