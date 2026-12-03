using System.Globalization;
using BookingManager.Services;
using BookingManager.Services.Channels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BookingManager.Pages.Admin;

/// <summary>予約経路ごとの集計（自社サイト・ホットペッパー・楽天・電話・店頭）。</summary>
public class ReportModel(ChannelReport report, ShopClock clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Month { get; set; }

    public DateOnly FirstDay { get; private set; }
    public IReadOnlyList<ChannelRow> Rows { get; private set; } = [];
    public int TotalCount => Rows.Sum(r => r.Count);
    public int TotalSales => Rows.Sum(r => r.Sales);
    public int TotalCommission => Rows.Sum(r => r.Commission);

    public async Task OnGetAsync()
    {
        var today = clock.Today;
        FirstDay = DateOnly.TryParseExact(Month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m)
            ? m : new DateOnly(today.Year, today.Month, 1);
        Rows = await report.MonthAsync(FirstDay.Year, FirstDay.Month);
    }
}
