namespace BookingManager.Models;

/// <summary>外部の予約サイトの予約を、どうやって受け取るか。</summary>
public enum ChannelImportMode
{
    /// <summary>管理画面に通知メールの本文を貼り付ける</summary>
    Paste = 0,

    /// <summary>お店のメールボックス（IMAP）を定期的に見に行く</summary>
    Imap = 1,
}

/// <summary>ほかの予約経路で埋まった枠を、外部サイト側でどう閉じるか。</summary>
public enum ChannelCloseMode
{
    /// <summary>「閉じる枠」の一覧に出し、お店の人が外部サイトの管理画面で閉じる</summary>
    Manual = 0,

    /// <summary>デモ: 自動で閉じたことにする（実際の接続には各サービスとの提携が必要）</summary>
    Simulated = 1,
}

/// <summary>外部の予約サイト（ホットペッパービューティー・楽天ビューティ）との連携の設定。</summary>
public class ChannelSetting
{
    public int Id { get; set; }
    public ReservationSource Source { get; set; }
    public bool Enabled { get; set; }
    public ChannelImportMode ImportMode { get; set; } = ChannelImportMode.Paste;
    public ChannelCloseMode CloseMode { get; set; } = ChannelCloseMode.Manual;

    /// <summary>手数料の目安（売上に対する %）。ご契約に合わせてお店が入れる。</summary>
    public double CommissionPercent { get; set; }

    /// <summary>通知メールの送り主（この文字を含むメールだけ取り込む。空ならすべて）。</summary>
    public string? SenderFilter { get; set; }

    public string? ImapHost { get; set; }
    public int ImapPort { get; set; } = 993;
    public string? ImapUser { get; set; }
    public string ImapFolder { get; set; } = "INBOX";

    public DateTime? LastImportedAt { get; set; }
    public DateTime? LastErrorAt { get; set; }
    public string? LastError { get; set; }
}

public enum ImportResult
{
    Imported = 0,
    Cancelled = 1,
    Changed = 2,
    Duplicate = 3,
    Conflict = 4,
    Failed = 5,
}

/// <summary>通知メールを取り込んだ記録（うまくいかなかったものも残す）。</summary>
public class ChannelImportLog
{
    public int Id { get; set; }
    public ReservationSource Source { get; set; }
    public DateTime ReceivedAt { get; set; }
    public string? Subject { get; set; }
    public string RawText { get; set; } = "";
    public ImportResult Result { get; set; }
    public string Message { get; set; } = "";
    public string? ExternalId { get; set; }
    public int? ReservationId { get; set; }
    public Reservation? Reservation { get; set; }

    /// <summary>「要確認」をお店の人が片付けたか。</summary>
    public bool Resolved { get; set; }
}

public enum SyncAction
{
    /// <summary>外部サイトで枠を閉じる（ほかの経路で予約が入った）</summary>
    Close = 0,

    /// <summary>外部サイトで枠を開ける（キャンセル・日時の変更で空いた）</summary>
    Open = 1,
}

public enum SyncStatus
{
    Pending = 0,
    Done = 1,
    Simulated = 2,
    Skipped = 3,
}

/// <summary>外部サイト側の枠を閉じる・開ける、の記録（やることの一覧）。</summary>
public class SlotSyncTask
{
    public int Id { get; set; }
    public ReservationSource Channel { get; set; }
    public SyncAction Action { get; set; }
    public int? ReservationId { get; set; }
    public Reservation? Reservation { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public string? StaffName { get; set; }
    public string? MenuName { get; set; }
    public SyncStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DoneAt { get; set; }
}
