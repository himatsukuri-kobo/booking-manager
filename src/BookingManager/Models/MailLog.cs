namespace BookingManager.Models;

public enum MailKind
{
    Confirmation = 0,
    Changed = 1,
    Cancelled = 2,
    Reminder = 3,
    ShopNotice = 4,
}

/// <summary>
/// 送ったメールの記録（送信箱）。デモでは実際には送らず、ここに残して管理画面で見せる。
/// SMTP で送る設定のときも、同じように記録を残す。
/// </summary>
public class MailLog
{
    public int Id { get; set; }
    public int? ReservationId { get; set; }
    public Reservation? Reservation { get; set; }
    public MailKind Kind { get; set; }
    public string To { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; }

    /// <summary>SMTP で実際に送れたか（送信箱モードでは false のまま）。</summary>
    public bool Delivered { get; set; }
    public string? Error { get; set; }
}
