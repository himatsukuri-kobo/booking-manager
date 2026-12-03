using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BookingManager.Pages.Admin;

/// <summary>送信したメール（送信箱）。予約確認・変更・キャンセル・前日のリマインド・お店への通知を見られる。</summary>
public class MailsModel(AppDbContext db, NotificationService notifications, IOptions<MailOptions> mailOptions) : PageModel
{
    private const int MaxRows = 200;

    [BindProperty(SupportsGet = true)] public int? Id { get; set; }
    [BindProperty(SupportsGet = true)] public MailKind? Kind { get; set; }

    public List<MailLog> Items { get; private set; } = [];
    public MailLog? Selected { get; private set; }
    public bool IsSmtp => mailOptions.Value.IsSmtp;

    public async Task OnGetAsync()
    {
        var query = db.MailLogs.AsNoTracking().Include(m => m.Reservation).AsQueryable();
        if (Kind is { } k) query = query.Where(m => m.Kind == k);
        Items = await query.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(MaxRows).ToListAsync();
        Selected = Id is { } id ? await db.MailLogs.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id) : Items.FirstOrDefault();
    }

    /// <summary>明日の予約のうち、まだリマインドを送っていないものに今すぐ送る（ふだんは自動で送る）。</summary>
    public async Task<IActionResult> OnPostSendRemindersAsync()
    {
        var count = await notifications.SendDueRemindersAsync();
        TempData["Message"] = count == 0
            ? "送るリマインドはありませんでした（明日の予約はすべて送信済みか、メールアドレスがありません）。"
            : $"明日の予約 {count} 件に、前日のリマインドを送りました。";
        return RedirectToPage(new { kind = MailKind.Reminder });
    }
}
