using BookingManager.Data;
using BookingManager.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Book;

/// <summary>予約の完了画面（予約が確定した直後だけ見せる）。</summary>
public class DoneModel(AppDbContext db, Services.ShopClock clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Code { get; set; }
    [BindProperty(SupportsGet = true)] public bool Created { get; set; }

    public Reservation? Reservation { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        // 予約番号だけで中身（お名前・電話番号）を見られないよう、作った直後のこのセッション以外は確認ページへ回す
        if (string.IsNullOrWhiteSpace(Code) || !Created) return RedirectToPage("/Book/Manage", new { code = Code });

        Reservation = await db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff)
            .FirstOrDefaultAsync(r => r.Code == Code.Trim().ToUpperInvariant());
        if (Reservation is null) return NotFound();

        // 完了画面は作ってから 30 分だけ（URL を共有されても、あとから個人情報が見えないように）
        return Reservation.CreatedAt > clock.Now.AddMinutes(-30) ? Page() : RedirectToPage("/Book/Manage", new { code = Code });
    }
}
