using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages;

public class IndexModel(AppDbContext db, AvailabilityService availability, ShopClock clock) : PageModel
{
    public ShopSetting Settings { get; private set; } = new();
    public List<Menu> Menus { get; private set; } = [];
    public List<BusinessHour> Hours { get; private set; } = [];
    public List<Holiday> UpcomingHolidays { get; private set; } = [];
    public List<Staff> StaffList { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Settings = await availability.GetSettingsAsync();
        Menus = await db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync();
        StaffList = await db.Staff.AsNoTracking().Include(s => s.Menus).Where(s => s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Id).ToListAsync();
        Hours = (await db.BusinessHours.AsNoTracking().ToListAsync())
            .OrderBy(h => ((int)h.DayOfWeek + 6) % 7) // 月曜はじまり
            .ToList();
        var today = clock.Today;
        UpcomingHolidays = await db.Holidays.AsNoTracking().Where(h => h.Date >= today).OrderBy(h => h.Date).Take(10).ToListAsync();
    }
}
