using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Book;

/// <summary>メニュー → 担当（指名）→ 日付 → 時間 の順に選ぶ画面。日時の変更（Change）でも使う。</summary>
public class IndexModel(AppDbContext db, AvailabilityService availability, ManageTokens tokens, ShopClock clock) : PageModel
{
    private const int DaysToShow = 21;

    [BindProperty(SupportsGet = true)] public int? MenuId { get; set; }
    [BindProperty(SupportsGet = true)] public int? StaffId { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Date { get; set; }

    /// <summary>日時の変更のときの札（予約の確認・変更ページから来る）。</summary>
    [BindProperty(SupportsGet = true)] public string? Change { get; set; }

    public ShopSetting Settings { get; private set; } = new();
    public List<Menu> Menus { get; private set; } = [];
    public Menu? Menu { get; private set; }
    public List<Staff> StaffOptions { get; private set; } = [];
    public Staff? SelectedStaff { get; private set; }
    public IReadOnlyList<DayAvailability> Days { get; private set; } = [];
    public IReadOnlyList<SlotOption> Slots { get; private set; } = [];
    public DayAvailability? SelectedDay { get; private set; }
    public Reservation? ChangingReservation { get; private set; }
    public Dictionary<int, Staff> StaffById { get; private set; } = [];

    public bool CanNominate => Menu is { AllowNomination: true } && StaffOptions.Count > 1;

    public async Task<IActionResult> OnGetAsync()
    {
        Settings = await availability.GetSettingsAsync();

        if (Change is not null)
        {
            var code = tokens.Read(Change);
            ChangingReservation = code is null ? null
                : await db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff).FirstOrDefaultAsync(r => r.Code == code);
            if (ChangingReservation is null || ChangingReservation.IsCancelled || ChangingReservation.IsExternal
                || !BookingService.CustomerCanChange(ChangingReservation, Settings, clock.Now))
            {
                TempData["Message"] = "日時を変更できる時間を過ぎたか、確認の有効期限（30分）が切れました。もう一度、予約番号と電話番号を入れてください。";
                return RedirectToPage("/Book/Manage");
            }

            MenuId = ChangingReservation.MenuId; // 変更では、メニューはそのまま
        }

        Menus = await db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync();
        if (MenuId is null)
        {
            return Page();
        }

        Menu = Menus.FirstOrDefault(m => m.Id == MenuId)
            ?? (ChangingReservation?.Menu is { } cm && cm.Id == MenuId ? cm : null);
        if (Menu is null)
        {
            return RedirectToPage();
        }

        StaffOptions = await availability.GetStaffForMenuAsync(Menu.Id);
        StaffById = StaffOptions.ToDictionary(s => s.Id);
        if (!CanNominate)
        {
            StaffId = null;
        }

        SelectedStaff = StaffId is { } sid ? StaffOptions.FirstOrDefault(s => s.Id == sid) : null;
        if (StaffId is not null && SelectedStaff is null)
        {
            StaffId = null;
        }

        Days = await availability.GetDaysAsync(Menu, DaysToShow, StaffId, ChangingReservation?.Id);
        SelectedDay = Days.FirstOrDefault(d => d.Date == Date)
            ?? Days.FirstOrDefault(d => d.AvailableCount > 0)
            ?? Days.FirstOrDefault();
        if (SelectedDay is not null)
        {
            Date = SelectedDay.Date;
            Slots = await availability.GetSlotsAsync(Menu, SelectedDay.Date, StaffId, forStaff: false, excludeReservationId: ChangingReservation?.Id);
        }

        return Page();
    }
}
