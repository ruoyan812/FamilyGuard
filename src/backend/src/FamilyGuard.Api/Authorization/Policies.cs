namespace FamilyGuard.Api.Authorization;

public static class Policies
{
    public const string ParentOnly = "ParentOnly";

    /// <summary>需要 TOTP 已启用（敏感接口）。</summary>
    public const string TotpVerified = "TotpVerified";
}
