using System.ComponentModel.DataAnnotations;
using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Admin;

/// <summary>
/// お店の人が予約を入れる（電話・店頭で受けた予約）。Id を付けると、その予約の日時・担当の変更になる。
/// お客さん向けの受付の締め切りは気にせず入れられるが、二重予約・定員オーバーは同じように防ぐ。
/// </summary>
public class NewReservationModel(AppDbContext db, AvailabilityService availability, BookingService booking, ShopClock clock) : PageModel
{
    public class CustomerInput
    {
        [Display(Name = "お名前")]
        [Required(ErrorMessage = "{0}を入力してください")]
        [StringLength(50)]
        public string Name { get; set; } = "";

        [Display(Name = "電話番号")]
        [Required(ErrorMessage = "{0}を入力してください")]
        [StringLength(20)]
        public string Phone { get; set; } = "";

        [Display(Name = "メールアドレス")]
        [EmailAddress(ErrorMessage = "メールアドレスの形が正しくありません")]
        [StringLength(100)]
        public string? Email { get; set; }

        [Display(Name = "メモ・ご要望")]
        [StringLength(500)]
        public string? Note { get; set; }

        [Display(Name = "人数")]
        [Range(1, 20, ErrorMessage = "{0}は{1}〜{2}名で入力してください")]
        public int PartySize { get; set; } = 1;

        public ReservationSource Source { get; set; } = ReservationSource.Phone;
    }

    [BindProperty(SupportsGet = true)] public int? Id { get; set; }
    [BindProperty(SupportsGet = true)] public int? MenuId { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Date { get; set; }
    [BindProperty(SupportsGet = true)] public int? StaffId { get; set; }
    [BindProperty] public DateTime? Start { get; set; }
    [BindProperty] public CustomerInput Input { get; set; } = new();

    public ShopSetting Settings { get; private set; } = new();
    public Reservation? Editing { get; private set; }
    public List<Menu> Menus { get; private set; } = [];
    public Menu? Menu { get; private set; }
    public List<Staff> StaffOptions { get; private set; } = [];
    public IReadOnlyList<SlotOption> Slots { get; private set; } = [];
    public DaySchedule? Schedule { get; private set; }
    public Dictionary<int, Staff> StaffById { get; private set; } = [];
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync()) return NotFound();
        return Page();
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        if (!await LoadAsync()) return NotFound();
        if (Start is null) { Error = "時間を選んでください。"; return Page(); }
        if (!ModelState.IsValid) return Page();

        var result = await booking.CreateAsync(new BookingRequest(
            MenuId!.Value, Start.Value, Input.Name, Input.Phone, Input.Email, Input.Note,
            StaffId, Input.PartySize, Input.Source, ByStaff: true));
        if (!result.Succeeded) { Error = result.Error; return Page(); }

        var r = result.Reservation!;
        TempData["Message"] = $"{MailTemplates.SourceName(r.Source)}予約を入れました：{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 {r.CustomerName} 様（予約番号 {r.Code}）"
            + (r.Email is null ? "" : "。確認メールを送りました。");
        return RedirectToPage("/Admin/Reservations", new { from = Fmt.Iso(DateOnly.FromDateTime(r.StartAt)), to = Fmt.Iso(DateOnly.FromDateTime(r.StartAt)) });
    }

    public async Task<IActionResult> OnPostRescheduleAsync()
    {
        ModelState.Clear(); // 変更ではお客さまの情報は使わない
        if (!await LoadAsync() || Editing is null) return NotFound();
        if (Start is null) { Error = "新しい時間を選んでください。"; return Page(); }

        var result = await booking.RescheduleAsync(Editing.Id, Start.Value, StaffId, byStaff: true);
        if (!result.Succeeded) { Error = result.Error; return Page(); }

        var r = result.Reservation!;
        TempData["Message"] = $"{r.CustomerName} 様の予約を {Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 に変更しました"
            + (r.Email is null ? "（メールアドレスがないので、お電話でお知らせください）。" : "。お客さんに変更のメールを送りました。");
        return RedirectToPage("/Admin/Reservations", new { from = Fmt.Iso(DateOnly.FromDateTime(r.StartAt)), to = Fmt.Iso(DateOnly.FromDateTime(r.StartAt)) });
    }

    private async Task<bool> LoadAsync()
    {
        Settings = await availability.GetSettingsAsync();
        Menus = await db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ToListAsync();

        if (Id is { } id)
        {
            Editing = await db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff).FirstOrDefaultAsync(r => r.Id == id);
            if (Editing is null || Editing.IsCancelled) return false;
            MenuId = Editing.MenuId;
            Date ??= DateOnly.FromDateTime(Editing.StartAt);
            if (!Request.Query.ContainsKey("staffId") && !Request.HasFormContentType && Editing.StaffRequested) StaffId = Editing.StaffId;
        }

        Date ??= clock.Today;
        MenuId ??= Menus.FirstOrDefault()?.Id;
        Menu = Editing?.Menu ?? Menus.FirstOrDefault(m => m.Id == MenuId);
        if (Menu is null) return Editing is null; // メニューがひとつもないときは空の画面

        StaffOptions = await availability.GetStaffForMenuAsync(Menu.Id);
        StaffById = StaffOptions.ToDictionary(s => s.Id);
        if (StaffId is { } sid && !StaffById.ContainsKey(sid)) StaffId = null;

        Schedule = await availability.GetScheduleAsync(Date.Value);
        Slots = await availability.GetSlotsAsync(Menu, Date.Value, StaffId, forStaff: true, excludeReservationId: Editing?.Id);
        return true;
    }
}
