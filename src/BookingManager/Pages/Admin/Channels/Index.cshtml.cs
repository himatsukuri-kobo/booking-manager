using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using BookingManager.Services.Channels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin.Channels;

/// <summary>
/// 外部の予約サイト（ホットペッパービューティー・楽天ビューティ）との連携のまとめ:
/// 要確認・外部サイトで閉じる枠・通知メールの取り込み・取り込みの記録。
/// </summary>
public class IndexModel(AppDbContext db, ExternalImportService importer, SlotSyncService sync, AvailabilityService availability, ShopClock clock) : PageModel
{
    public List<ChannelSetting> Channels { get; private set; } = [];
    public List<ChannelImportLog> NeedsAttention { get; private set; } = [];
    public List<SlotSyncTask> PendingTasks { get; private set; } = [];
    public List<SlotSyncTask> RecentAutoTasks { get; private set; } = [];
    public List<ChannelImportLog> Logs { get; private set; } = [];
    public ParsedExternalBooking? Preview { get; private set; }
    public string? PreviewError { get; private set; }

    [BindProperty] public string? MailText { get; set; }
    [BindProperty] public ReservationSource? MailSource { get; set; }

    public async Task OnGetAsync() => await LoadAsync();

    /// <summary>貼り付けた通知メールを取り込む。</summary>
    public async Task<IActionResult> OnPostImportAsync()
    {
        if (string.IsNullOrWhiteSpace(MailText))
        {
            TempData["Message"] = "通知メールの本文を貼り付けてください。";
            return RedirectToPage();
        }

        var log = await importer.ImportAsync(MailText, clock.Now, MailSource);
        TempData["Message"] = $"{ResultName(log.Result)}: {log.Message}";
        return RedirectToPage();
    }

    /// <summary>取り込みテスト: 読み取るだけで、台帳には入れない（本物のメールの書式を確かめる用）。</summary>
    public async Task<IActionResult> OnPostPreviewAsync()
    {
        await LoadAsync();
        if (string.IsNullOrWhiteSpace(MailText))
        {
            PreviewError = "通知メールの本文を貼り付けてください。";
            return Page();
        }

        Preview = ChannelMailParser.Parse(MailText, clock.Now, MailSource);
        return Page();
    }

    /// <summary>お試しの取り込み（デモ）: 空いている枠に、架空の通知メールを作って取り込む。</summary>
    public async Task<IActionResult> OnPostDemoAsync(ReservationSource source)
    {
        var settings = await availability.GetSettingsAsync();
        var menus = await db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ToListAsync();
        var random = Random.Shared;
        foreach (var menu in menus.OrderBy(_ => random.Next()))
        {
            for (var day = 1; day <= 7; day++)
            {
                var date = clock.Today.AddDays(day + random.Next(0, 3));
                var slots = (await availability.GetSlotsAsync(menu, date)).Where(s => s.Available).ToList();
                if (slots.Count == 0) continue;
                var slot = slots[random.Next(slots.Count)];
                var staffId = slot.FreeStaff.Count > 0 ? slot.FreeStaff[random.Next(slot.FreeStaff.Count)] : null;
                var staffName = staffId is { } sid ? (await db.Staff.AsNoTracking().FirstAsync(s => s.Id == sid)).Name : null;
                string[] names = ["森 美月", "石井 大地", "前田 結菜", "藤田 葵", "岡田 蒼", "長谷川 凛"];
                var id = source == ReservationSource.HotPepper ? $"BE{random.Next(10000000, 99999999)}" : $"RB-{random.Next(100000, 999999)}";
                var sample = ChannelMailSamples.Build(source, ExternalMailKind.New, id, slot.Start, menu.Name, menu.Price,
                    names[random.Next(names.Length)], random.Next(2) == 0 ? staffName : null, settings.ShopName);
                var log = await importer.ImportAsync(sample.Text, clock.Now, source, sample.Subject);
                TempData["Message"] = $"（デモ）{SlotSyncService.ChannelName(source)}の通知メールを作って取り込みました → {ResultName(log.Result)}: {log.Message}";
                return RedirectToPage();
            }
        }

        TempData["Message"] = "空いている枠が見つかりませんでした。";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostTaskDoneAsync(int id)
    {
        if (await sync.MarkDoneAsync(id)) TempData["Message"] = "外部サイトでの操作を「済み」にしました。";
        return RedirectToPage(null, null, "tasks");
    }

    public async Task<IActionResult> OnPostAllDoneAsync(ReservationSource channel)
    {
        var tasks = await db.SlotSyncTasks.Where(t => t.Channel == channel && t.Status == SyncStatus.Pending).ToListAsync();
        foreach (var t in tasks) { t.Status = SyncStatus.Done; t.DoneAt = clock.Now; }
        await db.SaveChangesAsync();
        TempData["Message"] = $"{SlotSyncService.ChannelName(channel)}の {tasks.Count} 件を「済み」にしました。";
        return RedirectToPage(null, null, "tasks");
    }

    public async Task<IActionResult> OnPostResolveAsync(int id)
    {
        var log = await db.ChannelImportLogs.FindAsync(id);
        if (log is not null) { log.Resolved = true; await db.SaveChangesAsync(); TempData["Message"] = "「要確認」を対応済みにしました。"; }
        return RedirectToPage();
    }

    public static string ResultName(ImportResult r) => r switch
    {
        ImportResult.Imported => "取り込み",
        ImportResult.Cancelled => "キャンセル",
        ImportResult.Changed => "日時の変更",
        ImportResult.Duplicate => "取り込み済み",
        ImportResult.Conflict => "要確認",
        _ => "取り込めませんでした",
    };

    public static string ResultBadge(ImportResult r) => r switch
    {
        ImportResult.Imported or ImportResult.Changed => "badge-ok",
        ImportResult.Cancelled or ImportResult.Duplicate => "badge-muted",
        ImportResult.Conflict => "badge-warn",
        _ => "badge-error",
    };

    private async Task LoadAsync()
    {
        Channels = await db.ChannelSettings.AsNoTracking().OrderBy(c => c.Source).ToListAsync();
        NeedsAttention = await db.ChannelImportLogs.AsNoTracking().Where(l => !l.Resolved).OrderByDescending(l => l.ReceivedAt).ToListAsync();
        var now = clock.Now;
        PendingTasks = await db.SlotSyncTasks.AsNoTracking().Where(t => t.Status == SyncStatus.Pending && t.EndAt > now).OrderBy(t => t.StartAt).ToListAsync();
        RecentAutoTasks = await db.SlotSyncTasks.AsNoTracking().Where(t => t.Status == SyncStatus.Simulated).OrderByDescending(t => t.CreatedAt).Take(5).ToListAsync();
        Logs = await db.ChannelImportLogs.AsNoTracking().Include(l => l.Reservation).OrderByDescending(l => l.ReceivedAt).Take(30).ToListAsync();
    }
}
