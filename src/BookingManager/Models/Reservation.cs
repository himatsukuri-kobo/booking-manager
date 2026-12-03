namespace BookingManager.Models;

public enum ReservationStatus
{
    Confirmed = 0,
    Cancelled = 1,
}

/// <summary>予約の受け方。</summary>
public enum ReservationSource
{
    Web = 0,
    Phone = 1,
    WalkIn = 2,

    /// <summary>ホットペッパービューティー（通知メールから取り込み）</summary>
    HotPepper = 3,

    /// <summary>楽天ビューティ（通知メールから取り込み）</summary>
    Rakuten = 4,
}

/// <summary>予約 1 件。時刻はお店の現地時間（Shop:TimeZone）で持つ。</summary>
public class Reservation
{
    public int Id { get; set; }

    /// <summary>お客さんに見せる予約番号（例: K7M2-Q9XA）。</summary>
    public string Code { get; set; } = "";

    public int MenuId { get; set; }
    public Menu? Menu { get; set; }

    /// <summary>担当（講師・スタイリストなど）。担当を決めないメニューなら null。</summary>
    public int? StaffId { get; set; }
    public Staff? Staff { get; set; }

    /// <summary>お客さんが担当を指名したか（false なら、お店が空いている人を割り当てた）。</summary>
    public bool StaffRequested { get; set; }

    /// <summary>人数（グループレッスンで、1 件の予約で何席使うか）。</summary>
    public int PartySize { get; set; } = 1;

    public ReservationSource Source { get; set; } = ReservationSource.Web;

    /// <summary>外部の予約サイトの予約番号（取り込んだ予約だけ。二重に取り込まないために使う）。</summary>
    public string? ExternalId { get; set; }

    public bool IsExternal => Source is ReservationSource.HotPepper or ReservationSource.Rakuten;

    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }

    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Email { get; set; }
    public string? Note { get; set; }

    public ReservationStatus Status { get; set; } = ReservationStatus.Confirmed;

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? CancelledAt { get; set; }

    /// <summary>前日のリマインドを送った日時（二重送信を防ぐ）。</summary>
    public DateTime? ReminderSentAt { get; set; }

    /// <summary>「予約の確認・変更」で電話番号を間違えた回数と、一時的に止めている期限。</summary>
    public int LookupFailures { get; set; }
    public DateTime? LookupLockedUntil { get; set; }

    public bool IsCancelled => Status == ReservationStatus.Cancelled;
}
