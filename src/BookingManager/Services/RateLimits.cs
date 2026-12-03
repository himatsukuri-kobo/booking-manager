namespace BookingManager.Services;

/// <summary>レート制限のポリシー名。</summary>
public static class RateLimits
{
    /// <summary>「予約の確認・変更」の本人確認（同じ IP から 1 分に 20 回まで）。</summary>
    public const string Lookup = "lookup";
}
