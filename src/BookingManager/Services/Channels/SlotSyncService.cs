using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Services.Channels;

/// <summary>
/// 予約が入った・変わった・キャンセルされたときに、ほかの予約経路（ホットペッパービューティー・楽天ビューティ）で
/// 「閉じる枠」「開ける枠」を記録する。
///
/// 外部サイトの枠を自動で閉じるには、各サービスとの提携（公式の連携）が必要。
/// それがない間は「手作業」モードで、やることの一覧に出し、お店の人が外部サイトの管理画面で閉じて「済み」にする。
/// 「デモ」モードでは、自動で閉じたことにする（画面に「デモ」と出す）。
/// </summary>
public sealed class SlotSyncService(AppDbContext db, ShopClock clock)
{
    public static string ChannelName(ReservationSource s) => s switch
    {
        ReservationSource.HotPepper => "ホットペッパービューティー",
        ReservationSource.Rakuten => "楽天ビューティ",
        ReservationSource.Phone => "電話",
        ReservationSource.WalkIn => "店頭",
        _ => "自社サイト",
    };

    public static string ShortName(ReservationSource s) => s switch
    {
        ReservationSource.HotPepper => "HPB",
        ReservationSource.Rakuten => "楽天",
        ReservationSource.Phone => "電話",
        ReservationSource.WalkIn => "店頭",
        _ => "Web",
    };

    public static readonly ReservationSource[] ExternalChannels = [ReservationSource.HotPepper, ReservationSource.Rakuten];

    public Task ReservationCreatedAsync(Reservation r, CancellationToken ct = default)
        => AddTasksAsync(r, SyncAction.Close, r.StartAt, r.EndAt, ct);

    public async Task ReservationChangedAsync(Reservation r, DateTime oldStart, DateTime oldEnd, CancellationToken ct = default)
    {
        await AddTasksAsync(r, SyncAction.Open, oldStart, oldEnd, ct);
        await AddTasksAsync(r, SyncAction.Close, r.StartAt, r.EndAt, ct);
    }

    public Task ReservationCancelledAsync(Reservation r, CancellationToken ct = default)
        => AddTasksAsync(r, SyncAction.Open, r.StartAt, r.EndAt, ct);

    /// <summary>お店の人が外部サイトで閉じた（開けた）ので「済み」にする。</summary>
    public async Task<bool> MarkDoneAsync(int taskId, CancellationToken ct = default)
    {
        var task = await db.SlotSyncTasks.FirstOrDefaultAsync(t => t.Id == taskId, ct);
        if (task is null || task.Status != SyncStatus.Pending) return false;
        task.Status = SyncStatus.Done;
        task.DoneAt = clock.Now;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task AddTasksAsync(Reservation r, SyncAction action, DateTime start, DateTime end, CancellationToken ct)
    {
        // 過ぎた時間の枠は、外部サイトでも操作できないので記録しない
        if (end <= clock.Now) return;

        var channels = await db.ChannelSettings.AsNoTracking().Where(c => c.Enabled).ToListAsync(ct);
        foreach (var channel in channels.Where(c => c.Source != r.Source))
        {
            var simulated = channel.CloseMode == ChannelCloseMode.Simulated;
            db.SlotSyncTasks.Add(new SlotSyncTask
            {
                Channel = channel.Source,
                Action = action,
                ReservationId = r.Id,
                StartAt = start,
                EndAt = end,
                StaffName = r.Staff?.Name,
                MenuName = r.Menu?.Name,
                Status = simulated ? SyncStatus.Simulated : SyncStatus.Pending,
                CreatedAt = clock.Now,
                DoneAt = simulated ? clock.Now : null,
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
