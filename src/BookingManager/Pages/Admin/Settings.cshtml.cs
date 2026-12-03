using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin;

/// <summary>お店の情報・曜日ごとの営業時間（定休日）・臨時休業日の設定。</summary>
public class SettingsModel(AppDbContext db, ShopClock clock) : PageModel
{
    public class HourInput
    {
        public DayOfWeek DayOfWeek { get; set; }
        public bool IsClosed { get; set; }
        public TimeOnly OpenTime { get; set; }
        public TimeOnly CloseTime { get; set; }
    }

    [BindProperty] public ShopSetting Shop { get; set; } = new();
    [BindProperty] public List<HourInput> Hours { get; set; } = [];
    [BindProperty] public DateOnly? NewHolidayDate { get; set; }
    [BindProperty] public string? NewHolidayNote { get; set; }

    public List<Holiday> Holidays { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Shop = await db.ShopSettings.AsNoTracking().OrderBy(s => s.Id).FirstAsync();
        Hours = await LoadHoursAsync();
        await LoadHolidaysAsync();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        // 臨時休業日の欄はこのボタンでは使わない
        ModelState.Remove(nameof(NewHolidayDate));
        ModelState.Remove(nameof(NewHolidayNote));

        for (var i = 0; i < Hours.Count; i++)
        {
            var h = Hours[i];
            if (!h.IsClosed && h.CloseTime <= h.OpenTime)
            {
                ModelState.AddModelError($"Hours[{i}].CloseTime", $"{Fmt.DayName(h.DayOfWeek)}: 終了は開始より後の時刻にしてください");
            }
        }

        if (!ModelState.IsValid)
        {
            await LoadHolidaysAsync();
            return Page();
        }

        var shop = await db.ShopSettings.OrderBy(s => s.Id).FirstAsync();
        shop.ShopName = Shop.ShopName.Trim();
        shop.Tagline = Shop.Tagline;
        shop.Phone = Shop.Phone;
        shop.Address = Shop.Address;
        shop.SlotIntervalMinutes = Shop.SlotIntervalMinutes;
        shop.BookingLeadMinutes = Shop.BookingLeadMinutes;
        shop.MaxDaysAhead = Shop.MaxDaysAhead;
        shop.ChangeDeadlineHours = Shop.ChangeDeadlineHours;
        shop.Description = Shop.Description;
        shop.Access = Shop.Access;
        shop.NotifyEmail = string.IsNullOrWhiteSpace(Shop.NotifyEmail) ? null : Shop.NotifyEmail.Trim();
        shop.StaffLabel = string.IsNullOrWhiteSpace(Shop.StaffLabel) ? "スタッフ" : Shop.StaffLabel.Trim();

        var hours = await db.BusinessHours.ToDictionaryAsync(h => h.DayOfWeek);
        foreach (var input in Hours)
        {
            if (!hours.TryGetValue(input.DayOfWeek, out var h))
            {
                h = new BusinessHour { DayOfWeek = input.DayOfWeek };
                db.BusinessHours.Add(h);
            }

            h.IsClosed = input.IsClosed;
            h.OpenTime = input.OpenTime;
            h.CloseTime = input.CloseTime;
        }

        await db.SaveChangesAsync();
        TempData["Message"] = "設定を保存しました。お客さんの予約画面にすぐ反映されます。";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostAddHolidayAsync()
    {
        if (NewHolidayDate is not { } date)
        {
            TempData["Message"] = "休業日の日付を選んでください。";
            return RedirectToPage();
        }

        if (await db.Holidays.AnyAsync(h => h.Date == date))
        {
            TempData["Message"] = $"{Fmt.Date(date)} はすでに休業日に入っています。";
            return RedirectToPage();
        }

        db.Holidays.Add(new Holiday { Date = date, Note = string.IsNullOrWhiteSpace(NewHolidayNote) ? null : NewHolidayNote.Trim() });
        await db.SaveChangesAsync();

        var start = date.ToDateTime(TimeOnly.MinValue);
        var existing = await db.Reservations.CountAsync(r => r.Status == ReservationStatus.Confirmed && r.StartAt >= start && r.StartAt < start.AddDays(1));
        TempData["Message"] = existing > 0
            ? $"{Fmt.Date(date)} を休業日にしました。この日には予約が {existing} 件入っています。お客さんへの連絡とキャンセルをお忘れなく。"
            : $"{Fmt.Date(date)} を休業日にしました。";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteHolidayAsync(int id)
    {
        var h = await db.Holidays.FindAsync(id);
        if (h is not null)
        {
            db.Holidays.Remove(h);
            await db.SaveChangesAsync();
            TempData["Message"] = $"{Fmt.Date(h.Date)} の休業日を取り消しました。";
        }

        return RedirectToPage();
    }

    private async Task<List<HourInput>> LoadHoursAsync()
    {
        var hours = await db.BusinessHours.AsNoTracking().ToDictionaryAsync(h => h.DayOfWeek);
        return Enumerable.Range(0, 7)
            .Select(i => (DayOfWeek)((i + 1) % 7)) // 月曜はじまり
            .Select(d => hours.TryGetValue(d, out var h)
                ? new HourInput { DayOfWeek = d, IsClosed = h.IsClosed, OpenTime = h.OpenTime, CloseTime = h.CloseTime }
                : new HourInput { DayOfWeek = d, IsClosed = true, OpenTime = new(10, 0), CloseTime = new(18, 0) })
            .ToList();
    }

    private async Task LoadHolidaysAsync()
    {
        var today = clock.Today;
        Holidays = await db.Holidays.AsNoTracking().Where(h => h.Date >= today).OrderBy(h => h.Date).ToListAsync();
    }
}
