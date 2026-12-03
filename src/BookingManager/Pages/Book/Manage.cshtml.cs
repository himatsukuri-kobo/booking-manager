using Microsoft.EntityFrameworkCore;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace BookingManager.Pages.Book;

/// <summary>
/// お客さんの「予約の確認・変更」。予約番号と電話番号で本人を確かめ、日時の変更・キャンセルができる。
/// 本人確認が済むと、期限付きの札（t）を URL に付けて進む（電話番号は URL に載せない）。
/// </summary>
[EnableRateLimiting(RateLimits.Lookup)]
public class ManageModel(BookingService booking, AvailabilityService availability, ManageTokens tokens, ShopClock clock, Data.AppDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Code { get; set; }
    [BindProperty(SupportsGet = true)] public string? T { get; set; }
    [BindProperty] public string? Phone { get; set; }

    public ShopSetting Settings { get; private set; } = new();
    public Reservation? Reservation { get; private set; }
    public string? Error { get; private set; }
    public bool CanChange { get; private set; }
    public DateTime Deadline { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        Settings = await availability.GetSettingsAsync();
        if (T is null) return Page();

        var code = tokens.Read(T);
        if (code is null)
        {
            Error = "確認の有効期限（30分）が切れました。もう一度、予約番号と電話番号を入れてください。";
            T = null;
            return Page();
        }

        Reservation = await db.Reservations.Include(r => r.Menu).Include(r => r.Staff).FirstOrDefaultAsync(r => r.Code == code);
        if (Reservation is null) return RedirectToPage();

        Deadline = BookingService.ChangeDeadline(Reservation, Settings);
        CanChange = BookingService.CustomerCanChange(Reservation, Settings, clock.Now);
        return Page();
    }

    public async Task<IActionResult> OnPostLookupAsync()
    {
        Settings = await availability.GetSettingsAsync();
        var result = await booking.LookupAsync(Code, Phone);
        switch (result.Status)
        {
            case LookupStatus.Ok:
                return RedirectToPage(new { t = tokens.Issue(result.Reservation!.Code) });
            case LookupStatus.Locked:
                Error = $"確認を続けて間違えたため、この予約番号での確認を{(int)BookingService.LookupLockTime.TotalMinutes}分ほど止めています。お急ぎの場合はお電話（{Settings.Phone}）でご連絡ください。";
                break;
            default:
                Error = "予約番号か電話番号が違います。ご予約のときの電話番号を入れてください。";
                break;
        }

        Phone = null;
        return Page();
    }

    public async Task<IActionResult> OnPostCancelAsync()
    {
        Settings = await availability.GetSettingsAsync();
        var code = tokens.Read(T);
        var r = code is null ? null : await db.Reservations.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code);
        if (r is null)
        {
            TempData["Message"] = "確認の有効期限が切れました。もう一度、予約番号と電話番号を入れてください。";
            return RedirectToPage();
        }

        if (r.IsExternal || !BookingService.CustomerCanChange(r, Settings, clock.Now))
        {
            TempData["Message"] = $"ご自身でキャンセルできる時間を過ぎました。お手数ですが、お電話（{Settings.Phone}）でご連絡ください。";
            return RedirectToPage(new { t = T });
        }

        await booking.CancelAsync(r.Id);
        TempData["Message"] = "ご予約をキャンセルしました。またのご利用をお待ちしております。";
        return RedirectToPage(new { t = T });
    }
}
