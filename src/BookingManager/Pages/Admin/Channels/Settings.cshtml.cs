using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services.Channels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin.Channels;

/// <summary>外部の予約サイトごとの、つなぐ／止める・取り込み方・枠の閉じ方・手数料・IMAP の設定。</summary>
public class SettingsModel(AppDbContext db, ImapMailImporter imap, IConfiguration config) : PageModel
{
    public class ChannelInput
    {
        public ReservationSource Source { get; set; }
        public bool Enabled { get; set; }
        public ChannelImportMode ImportMode { get; set; }
        public ChannelCloseMode CloseMode { get; set; }
        public double CommissionPercent { get; set; }
        public string? SenderFilter { get; set; }
        public string? ImapHost { get; set; }
        public int ImapPort { get; set; } = 993;
        public string? ImapUser { get; set; }
        public string ImapFolder { get; set; } = "INBOX";
    }

    [BindProperty] public List<ChannelInput> Items { get; set; } = [];
    public List<ChannelSetting> Channels { get; private set; } = [];

    public bool HasPassword(ReservationSource s) => !string.IsNullOrEmpty(config[$"Channels:{s}:ImapPassword"]);

    public async Task OnGetAsync()
    {
        Channels = await db.ChannelSettings.AsNoTracking().OrderBy(c => c.Source).ToListAsync();
        Items = Channels.Select(c => new ChannelInput
        {
            Source = c.Source, Enabled = c.Enabled, ImportMode = c.ImportMode, CloseMode = c.CloseMode, CommissionPercent = c.CommissionPercent,
            SenderFilter = c.SenderFilter, ImapHost = c.ImapHost, ImapPort = c.ImapPort, ImapUser = c.ImapUser, ImapFolder = c.ImapFolder,
        }).ToList();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var channels = await db.ChannelSettings.ToDictionaryAsync(c => c.Source);
        foreach (var i in Items)
        {
            if (!channels.TryGetValue(i.Source, out var c))
            {
                c = new ChannelSetting { Source = i.Source };
                db.ChannelSettings.Add(c);
            }

            c.Enabled = i.Enabled;
            c.ImportMode = i.ImportMode;
            c.CloseMode = i.CloseMode;
            c.CommissionPercent = Math.Clamp(i.CommissionPercent, 0, 100);
            c.SenderFilter = Trim(i.SenderFilter, 100);
            c.ImapHost = Trim(i.ImapHost, 100);
            c.ImapPort = i.ImapPort is > 0 and < 65536 ? i.ImapPort : 993;
            c.ImapUser = Trim(i.ImapUser, 100);
            c.ImapFolder = Trim(i.ImapFolder, 50) ?? "INBOX";
            if (c.Enabled) { c.LastError = null; c.LastErrorAt = null; }
        }

        await db.SaveChangesAsync();
        TempData["Message"] = "連携の設定を保存しました。";
        return RedirectToPage();
    }

    /// <summary>IMAP をいますぐ見に行く（設定の確認用）。</summary>
    public async Task<IActionResult> OnPostPollAsync(ReservationSource source)
    {
        var c = await db.ChannelSettings.AsNoTracking().FirstOrDefaultAsync(x => x.Source == source);
        if (c is null) return RedirectToPage();
        var n = await imap.PollAsync(c);
        var after = await db.ChannelSettings.AsNoTracking().FirstAsync(x => x.Source == source);
        TempData["Message"] = after.LastError is not null && after.LastErrorAt > DateTime.MinValue && n == 0
            ? $"{SlotSyncService.ChannelName(source)}: {after.LastError}"
            : $"{SlotSyncService.ChannelName(source)}: 新しい通知メールを {n} 件取り込みました。";
        return RedirectToPage();
    }

    private static string? Trim(string? s, int max)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        return s.Length > max ? s[..max] : s;
    }
}
