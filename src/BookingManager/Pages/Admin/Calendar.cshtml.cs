using System.Globalization;
using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin;

public class CalendarModel(AppDbContext db, ShopClock clock) : PageModel
{
    public sealed record Cell(DateOnly Date, bool InMonth, bool IsClosed, string? ClosedReason, List<Reservation> Items);

    [BindProperty(SupportsGet = true)] public string? Month { get; set; }

    public DateOnly FirstDay { get; private set; }
    public DateOnly Today { get; private set; }
    public List<Cell> Cells { get; private set; } = [];
    public int MonthTotal { get; private set; }

    public async Task OnGetAsync()
    {
        Today = clock.Today;
        FirstDay = DateOnly.TryParseExact(Month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m
            : new DateOnly(Today.Year, Today.Month, 1);

        // 日曜はじまりで 6 週ぶんのマスを作る
        var gridStart = FirstDay.AddDays(-(int)FirstDay.DayOfWeek);
        var gridEnd = gridStart.AddDays(42);
        var from = gridStart.ToDateTime(TimeOnly.MinValue);
        var to = gridEnd.ToDateTime(TimeOnly.MinValue);

        var reservations = await db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff)
            .Where(r => r.Status == ReservationStatus.Confirmed && r.StartAt >= from && r.StartAt < to)
            .OrderBy(r => r.StartAt)
            .ToListAsync();
        var byDay = reservations.ToLookup(r => DateOnly.FromDateTime(r.StartAt));
        var hours = await db.BusinessHours.AsNoTracking().ToDictionaryAsync(h => h.DayOfWeek);
        var holidays = await db.Holidays.AsNoTracking().Where(h => h.Date >= gridStart && h.Date < gridEnd).ToDictionaryAsync(h => h.Date);

        for (var d = gridStart; d < gridEnd; d = d.AddDays(1))
        {
            string? reason = holidays.TryGetValue(d, out var h) ? (h.Note ?? "休業日")
                : hours.TryGetValue(d.DayOfWeek, out var bh) && bh.IsClosed ? "定休日" : null;
            Cells.Add(new Cell(d, d.Month == FirstDay.Month, reason is not null, reason, byDay[d].ToList()));
        }

        MonthTotal = Cells.Where(c => c.InMonth).Sum(c => c.Items.Count);
    }
}
