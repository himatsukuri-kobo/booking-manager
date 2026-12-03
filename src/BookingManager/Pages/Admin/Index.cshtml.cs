using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin;

public class IndexModel(AppDbContext db, ShopClock clock) : PageModel
{
    public DateOnly Today { get; private set; }
    public List<Reservation> TodayReservations { get; private set; } = [];
    public List<Reservation> TomorrowReservations { get; private set; } = [];
    public int NextSevenDaysCount { get; private set; }
    public int ThisMonthCount { get; private set; }
    public int ThisMonthSales { get; private set; }
    public List<Reservation> RecentlyCreated { get; private set; } = [];
    public int MailsToday { get; private set; }
    public int NeedsAttention { get; private set; }
    public int PendingSyncTasks { get; private set; }

    public async Task OnGetAsync()
    {
        Today = clock.Today;
        var start = Today.ToDateTime(TimeOnly.MinValue);
        var monthStart = new DateTime(start.Year, start.Month, 1);

        var confirmed = db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff).Where(r => r.Status == ReservationStatus.Confirmed);
        TodayReservations = await confirmed.Where(r => r.StartAt >= start && r.StartAt < start.AddDays(1)).OrderBy(r => r.StartAt).ToListAsync();
        TomorrowReservations = await confirmed.Where(r => r.StartAt >= start.AddDays(1) && r.StartAt < start.AddDays(2)).OrderBy(r => r.StartAt).ToListAsync();
        NextSevenDaysCount = await confirmed.CountAsync(r => r.StartAt >= start && r.StartAt < start.AddDays(7));
        var month = await confirmed.Where(r => r.StartAt >= monthStart && r.StartAt < monthStart.AddMonths(1)).ToListAsync();
        ThisMonthCount = month.Count;
        ThisMonthSales = month.Sum(r => (r.Menu?.Price ?? 0) * r.PartySize);
        MailsToday = await db.MailLogs.CountAsync(m => m.CreatedAt >= start);
        NeedsAttention = await db.ChannelImportLogs.CountAsync(l => !l.Resolved);
        var now = clock.Now;
        PendingSyncTasks = await db.SlotSyncTasks.CountAsync(t => t.Status == SyncStatus.Pending && t.EndAt > now);
        RecentlyCreated = await db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff)
            .OrderByDescending(r => r.CreatedAt).Take(5).ToListAsync();
    }
}
