using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Services;

/// <summary>日付ごとの空き状況（日付を選ぶ画面の ○ △ × に使う）。</summary>
public sealed record DayAvailability(DateOnly Date, bool IsOpen, int AvailableCount, int TotalCount)
{
    public string Mark => !IsOpen || TotalCount == 0 ? "休" : AvailableCount == 0 ? "×" : AvailableCount <= 2 ? "△" : "○";
}

/// <summary>DB から営業時間・休業日・担当・予約を読み、SlotPlanner で空き枠を出す。</summary>
public sealed class AvailabilityService(AppDbContext db, ShopClock clock)
{
    public async Task<ShopSetting> GetSettingsAsync(CancellationToken ct = default)
        => await db.ShopSettings.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(ct) ?? new ShopSetting { ShopName = "予約管理ツール" };

    public static SlotRules ToRules(ShopSetting s) => new(s.SlotIntervalMinutes, s.BookingLeadMinutes, s.MaxDaysAhead);

    /// <summary>お店の人が入れるとき（電話予約など）のルール。受付の締め切りは気にせず、1 年先まで入れられる。</summary>
    public static SlotRules ToStaffRules(ShopSetting s) => new(s.SlotIntervalMinutes, 0, 365);

    public async Task<DaySchedule> GetScheduleAsync(DateOnly date, CancellationToken ct = default)
    {
        if (await db.Holidays.AnyAsync(h => h.Date == date, ct))
        {
            return DaySchedule.Closed;
        }

        var hour = await db.BusinessHours.AsNoTracking().FirstOrDefaultAsync(h => h.DayOfWeek == date.DayOfWeek, ct);
        return ToSchedule(hour);
    }

    /// <summary>メニューの担当（在籍中の人だけ、表示順）を読んで、計算用の形にする。</summary>
    public async Task<MenuSpec> GetMenuSpecAsync(Menu menu, CancellationToken ct = default)
    {
        var staffIds = await db.Staff.AsNoTracking()
            .Where(s => s.IsActive && s.Menus.Any(m => m.Id == menu.Id))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(ct);
        return new MenuSpec(menu.Id, menu.DurationMinutes, Math.Max(1, menu.Capacity), staffIds, menu.ParseFixedStartTimes());
    }

    /// <summary>メニューを担当できる人（在籍中・表示順）。</summary>
    public async Task<List<Staff>> GetStaffForMenuAsync(int menuId, CancellationToken ct = default)
        => await db.Staff.AsNoTracking()
            .Where(s => s.IsActive && s.Menus.Any(m => m.Id == menuId))
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyCollection<int>> GetWorkingStaffIdsAsync(DateOnly date, CancellationToken ct = default)
    {
        var staff = await db.Staff.AsNoTracking().Where(s => s.IsActive).ToListAsync(ct);
        return staff.Where(s => !s.IsOffOn(date.DayOfWeek)).Select(s => s.Id).ToHashSet();
    }

    public async Task<IReadOnlyList<BookedItem>> GetBookedItemsAsync(DateTime from, DateTime to, int? excludeReservationId = null, CancellationToken ct = default)
    {
        return await db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Confirmed && r.StartAt < to && r.EndAt > from)
            .Where(r => excludeReservationId == null || r.Id != excludeReservationId)
            .Select(r => new BookedItem(r.StartAt, r.EndAt, r.StaffId, r.MenuId, r.PartySize))
            .ToListAsync(ct);
    }

    /// <summary>ある日の枠（お客さん向けのルール）。</summary>
    public Task<IReadOnlyList<SlotOption>> GetSlotsAsync(Menu menu, DateOnly date, int? staffId = null, CancellationToken ct = default)
        => GetSlotsAsync(menu, date, staffId, forStaff: false, excludeReservationId: null, ct);

    /// <param name="forStaff">お店の人が入れるとき（受付の締め切りを気にしない）</param>
    /// <param name="excludeReservationId">日時の変更のとき、変更する予約そのものは「埋まっている」に数えない</param>
    public async Task<IReadOnlyList<SlotOption>> GetSlotsAsync(
        Menu menu, DateOnly date, int? staffId, bool forStaff, int? excludeReservationId, CancellationToken ct = default)
    {
        var settings = await GetSettingsAsync(ct);
        var schedule = await GetScheduleAsync(date, ct);
        var spec = await GetMenuSpecAsync(menu, ct);
        var working = await GetWorkingStaffIdsAsync(date, ct);
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var booked = await GetBookedItemsAsync(dayStart, dayStart.AddDays(1), excludeReservationId, ct);
        var rules = forStaff ? ToStaffRules(settings) : ToRules(settings);
        return SlotPlanner.GetOptions(date, schedule, spec, working, booked, rules, clock.Now, staffId);
    }

    /// <summary>今日から days 日分の空き状況を、まとめて 1 回ずつのクエリで計算する。</summary>
    public async Task<IReadOnlyList<DayAvailability>> GetDaysAsync(
        Menu menu, int days, int? staffId = null, int? excludeReservationId = null, CancellationToken ct = default)
    {
        var settings = await GetSettingsAsync(ct);
        var rules = ToRules(settings);
        var now = clock.Now;
        var from = clock.Today;
        var to = from.AddDays(Math.Min(days, settings.MaxDaysAhead + 1));

        var spec = await GetMenuSpecAsync(menu, ct);
        var staff = await db.Staff.AsNoTracking().Where(s => s.IsActive).ToListAsync(ct);
        var hours = await db.BusinessHours.AsNoTracking().ToDictionaryAsync(h => h.DayOfWeek, ct);
        var holidays = (await db.Holidays.AsNoTracking().Where(h => h.Date >= from && h.Date < to).Select(h => h.Date).ToListAsync(ct)).ToHashSet();
        var booked = await GetBookedItemsAsync(from.ToDateTime(TimeOnly.MinValue), to.ToDateTime(TimeOnly.MinValue), excludeReservationId, ct);

        var result = new List<DayAvailability>();
        for (var d = from; d < to; d = d.AddDays(1))
        {
            var schedule = holidays.Contains(d) ? DaySchedule.Closed : ToSchedule(hours.GetValueOrDefault(d.DayOfWeek));
            var working = staff.Where(s => !s.IsOffOn(d.DayOfWeek)).Select(s => s.Id).ToHashSet();
            var slots = SlotPlanner.GetOptions(d, schedule, spec, working, booked, rules, now, staffId);
            result.Add(new DayAvailability(d, schedule.IsOpen, slots.Count(s => s.Available), slots.Count));
        }

        return result;
    }

    private static DaySchedule ToSchedule(BusinessHour? hour)
        => hour is null || hour.IsClosed ? DaySchedule.Closed : new DaySchedule(true, hour.OpenTime, hour.CloseTime);
}
