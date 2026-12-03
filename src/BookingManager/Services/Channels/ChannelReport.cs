using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Services.Channels;

/// <summary>予約経路ごとの1か月の集計。</summary>
public sealed record ChannelRow(ReservationSource Source, int Count, int Cancelled, int Sales, double CommissionPercent)
{
    public int Commission => (int)Math.Round(Sales * CommissionPercent / 100.0);
    public int Net => Sales - Commission;
}

public sealed class ChannelReport(AppDbContext db)
{
    public static readonly ReservationSource[] Order =
        [ReservationSource.Web, ReservationSource.HotPepper, ReservationSource.Rakuten, ReservationSource.Phone, ReservationSource.WalkIn];

    /// <summary>その月に来店予定の予約を、経路ごとに数える（売上はキャンセルを除く）。</summary>
    public async Task<IReadOnlyList<ChannelRow>> MonthAsync(int year, int month, CancellationToken ct = default)
    {
        var from = new DateTime(year, month, 1);
        var to = from.AddMonths(1);
        var items = await db.Reservations.AsNoTracking().Include(r => r.Menu)
            .Where(r => r.StartAt >= from && r.StartAt < to)
            .Select(r => new { r.Source, r.Status, Price = (r.Menu == null ? 0 : r.Menu.Price) * r.PartySize })
            .ToListAsync(ct);
        var rates = await db.ChannelSettings.AsNoTracking().ToDictionaryAsync(c => c.Source, c => c.CommissionPercent, ct);

        return Order.Select(s =>
        {
            var list = items.Where(i => i.Source == s).ToList();
            var active = list.Where(i => i.Status == ReservationStatus.Confirmed).ToList();
            return new ChannelRow(s, active.Count, list.Count - active.Count, active.Sum(i => i.Price), rates.GetValueOrDefault(s));
        }).ToList();
    }
}
