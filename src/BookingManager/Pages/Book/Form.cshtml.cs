using System.ComponentModel.DataAnnotations;
using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Pages.Book;

public class BookingInput
{
    [Display(Name = "お名前")]
    [Required(ErrorMessage = "{0}を入力してください")]
    [StringLength(50, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string Name { get; set; } = "";

    [Display(Name = "電話番号")]
    [Required(ErrorMessage = "{0}を入力してください")]
    [StringLength(20, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string Phone { get; set; } = "";

    [Display(Name = "メールアドレス")]
    [EmailAddress(ErrorMessage = "メールアドレスの形が正しくありません")]
    [StringLength(100, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string? Email { get; set; }

    [Display(Name = "ご要望・ご質問")]
    [StringLength(500, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string? Note { get; set; }
}

/// <summary>お客さま情報の入力 → 確認 → 登録。日時の変更（Change）では、確認して変更するだけ。</summary>
public class FormModel(AppDbContext db, AvailabilityService availability, BookingService booking, ManageTokens tokens, ShopClock clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public int MenuId { get; set; }
    [BindProperty(SupportsGet = true)] public DateTime Start { get; set; }
    [BindProperty(SupportsGet = true)] public int? StaffId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Change { get; set; }
    [BindProperty] public BookingInput Input { get; set; } = new();

    public ShopSetting Settings { get; private set; } = new();
    public Menu? Menu { get; private set; }
    public Staff? Staff { get; private set; }
    public Reservation? ChangingReservation { get; private set; }
    public bool IsReview { get; private set; }
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Book/Index");

        var slots = await availability.GetSlotsAsync(Menu!, DateOnly.FromDateTime(Start), StaffId, false, ChangingReservation?.Id);
        if (!slots.Any(s => s.Available && s.Start == Start))
        {
            Error = BookingService.SlotTakenMessage;
        }

        return Page();
    }

    /// <summary>入力内容の確認画面を出す。</summary>
    public async Task<IActionResult> OnPostReviewAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Book/Index");

        Input.Name = BookingService.Normalize(Input.Name);
        Input.Phone = BookingService.NormalizePhone(Input.Phone);
        Input.Email = string.IsNullOrWhiteSpace(Input.Email) ? null : BookingService.Normalize(Input.Email);
        ModelState.Clear();
        TryValidateModel(Input, nameof(Input));
        if (!string.IsNullOrEmpty(Input.Phone) && !BookingService.IsValidPhone(Input.Phone))
        {
            ModelState.AddModelError("Input.Phone", "電話番号は、0から始まる10〜11桁の数字で入力してください（ハイフンはあってもなくても大丈夫です）");
        }

        IsReview = ModelState.IsValid;
        return Page();
    }

    /// <summary>確認画面から「修正する」。</summary>
    public async Task<IActionResult> OnPostEditAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Book/Index");
        ModelState.Clear();
        return Page();
    }

    /// <summary>予約を確定する。この時点でもう一度空きを確かめる（二重予約の防止）。</summary>
    public async Task<IActionResult> OnPostSubmitAsync()
    {
        if (!await LoadAsync()) return RedirectToPage("/Book/Index");
        if (ChangingReservation is not null) return await OnPostChangeAsync();

        var result = await booking.CreateAsync(new BookingRequest(MenuId, Start, Input.Name, Input.Phone, Input.Email, Input.Note, StaffId));
        if (!result.Succeeded)
        {
            Error = result.Error;
            return Page();
        }

        return RedirectToPage("/Book/Done", new { code = result.Reservation!.Code, created = true });
    }

    /// <summary>日時の変更を確定する。</summary>
    public async Task<IActionResult> OnPostChangeAsync()
    {
        if (!await LoadAsync() || ChangingReservation is null) return RedirectToPage("/Book/Manage");

        var result = await booking.RescheduleAsync(ChangingReservation.Id, Start, StaffId, byStaff: false);
        if (!result.Succeeded)
        {
            Error = result.Error;
            return Page();
        }

        TempData["Message"] = "ご予約の日時を変更しました。";
        return RedirectToPage("/Book/Manage", new { t = Change });
    }

    private async Task<bool> LoadAsync()
    {
        Settings = await availability.GetSettingsAsync();
        if (Change is not null)
        {
            var code = tokens.Read(Change);
            ChangingReservation = code is null ? null
                : await db.Reservations.AsNoTracking().Include(r => r.Menu).Include(r => r.Staff).FirstOrDefaultAsync(r => r.Code == code);
            if (ChangingReservation is null || ChangingReservation.IsExternal || !BookingService.CustomerCanChange(ChangingReservation, Settings, clock.Now)) return false;
            MenuId = ChangingReservation.MenuId;
        }

        Menu = await db.Menus.AsNoTracking().FirstOrDefaultAsync(m => m.Id == MenuId && (m.IsActive || ChangingReservation != null));
        if (Menu is null || Start == default) return false;

        if (StaffId is { } sid)
        {
            Staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && s.IsActive);
            if (Staff is null) StaffId = null;
        }

        return true;
    }
}
