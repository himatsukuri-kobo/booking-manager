using Microsoft.AspNetCore.DataProtection;

namespace BookingManager.Services;

/// <summary>
/// 「予約の確認・変更」で本人確認が済んだことを示す、期限付きの札（予約番号を暗号化したもの）。
/// 電話番号を URL に載せずに、変更・キャンセルの画面へ進めるようにする。
/// </summary>
public sealed class ManageTokens(IDataProtectionProvider provider)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private readonly ITimeLimitedDataProtector _protector =
        provider.CreateProtector("BookingManager.ManageReservation").ToTimeLimitedDataProtector();

    public string Issue(string reservationCode) => _protector.Protect(reservationCode, Lifetime);

    /// <summary>札が正しく期限内なら予約番号を返す。</summary>
    public string? Read(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        try
        {
            return _protector.Unprotect(token);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }
}
