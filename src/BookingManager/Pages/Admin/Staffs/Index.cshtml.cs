using BookingManager.Data;
using BookingManager.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin.Staffs;

public class IndexModel(AppDbContext db, Services.ShopClock clock) : PageModel
{
    public List<Models.Staff> Items { get; private set; } = [];
    public string StaffLabel { get; private set; } = "スタッフ";
    public Dictionary<int, int> UpcomingCount { get; private set; } = [];

    public async Task OnGetAsync()
    {
        StaffLabel = (await db.ShopSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync())?.StaffLabel ?? "スタッフ";
        Items = await db.Staff.AsNoTracking().Include(s => s.Menus).OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync();
        var from = clock.Today.ToDateTime(TimeOnly.MinValue);
        UpcomingCount = await db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Confirmed && r.StartAt >= from && r.StartAt < from.AddDays(7) && r.StaffId != null)
            .GroupBy(r => r.StaffId!.Value)
            .ToDictionaryAsync(g => g.Key, g => g.Count());
    }
}
