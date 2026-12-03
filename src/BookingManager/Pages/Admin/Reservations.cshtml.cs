using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin;

public class ReservationsModel(AppDbContext db, BookingService booking, ShopClock clock) : PageModel
{
    private const int MaxRows = 300;

    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true)] public string Status { get; set; } = "active";
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public int? StaffId { get; set; }
    [BindProperty(SupportsGet = true)] public ReservationSource? Source { get; set; }

    public List<Staff> StaffList { get; private set; } = [];
    public string StaffLabel { get; private set; } = "担当";

    public List<Reservation> Items { get; private set; } = [];
    public bool Truncated { get; private set; }

    public async Task OnGetAsync()
    {
        From ??= clock.Today;
        StaffList = await db.Staff.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
        StaffLabel = (await db.ShopSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync())?.StaffLabel ?? "担当";
        var list = await Filtered().Take(MaxRows + 1).ToListAsync();
        Truncated = list.Count > MaxRows;
        Items = list.Take(MaxRows).ToList();
    }

    /// <summary>今の絞り込み条件のまま CSV をダウンロードする。</summary>
    public async Task<IActionResult> OnGetCsvAsync()
    {
        var list = await Filtered().ToListAsync();
        var bytes = CsvExporter.ToBytes(list);
        return File(bytes, "text/csv; charset=utf-8", $"reservations_{clock.Now:yyyyMMdd_HHmm}.csv");
    }

    public async Task<IActionResult> OnPostCancelAsync(int id)
    {
        var r = await db.Reservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (r is not null && await booking.CancelAsync(id))
        {
            TempData["Message"] = $"{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 {r.CustomerName} 様の予約をキャンセルしました。枠は空きに戻りました。"
                + (string.IsNullOrEmpty(r.Email) ? "（メールアドレスがないので、お電話でお知らせください）" : "お客さんにキャンセルのメールを送りました。");
        }

        return RedirectToPage(new { From, To, Status, Q, StaffId, Source });
    }

    private IQueryable<Reservation> Filtered()
    {
        var query = db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff).AsQueryable();
        if (StaffId is { } sid) query = query.Where(r => r.StaffId == sid);
        if (Source is { } src) query = query.Where(r => r.Source == src);
        if (From is { } from)
        {
            var f = from.ToDateTime(TimeOnly.MinValue);
            query = query.Where(r => r.StartAt >= f);
        }

        if (To is { } to)
        {
            var t = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
            query = query.Where(r => r.StartAt < t);
        }

        query = Status switch
        {
            "active" => query.Where(r => r.Status == ReservationStatus.Confirmed),
            "cancelled" => query.Where(r => r.Status == ReservationStatus.Cancelled),
            _ => query,
        };

        if (!string.IsNullOrWhiteSpace(Q))
        {
            var q = BookingService.Normalize(Q);
            var code = q.ToUpperInvariant();
            query = query.Where(r => r.CustomerName.Contains(q) || r.Phone.Contains(q) || r.Code.Contains(code));
        }

        return query.OrderBy(r => r.StartAt);
    }
}
