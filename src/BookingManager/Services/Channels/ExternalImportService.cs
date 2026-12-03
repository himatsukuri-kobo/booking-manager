using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Services.Channels;

/// <summary>
/// 外部の予約サイトの通知メールを読み取って、自社の台帳に入れる。
/// ・新規: 台帳に入れる（自社サイト・電話の予約と同じ空き枠の計算で、二重予約にならないか確かめる）
/// ・キャンセル: 取り込んだ予約をキャンセルにする
/// ・変更: 取り込んだ予約の日時を変える
/// 同じ予約番号のメールを2回取り込んでも、2件にはならない。
/// 外部サイトで確定した予約は断れないので、自社の予約と重なるときは「要確認」として残し、お店の人に知らせる。
/// </summary>
public sealed class ExternalImportService(AppDbContext db, BookingService booking, ShopClock clock)
{
    public async Task<ChannelImportLog> ImportAsync(string text, DateTime receivedAt, ReservationSource? hint = null, string? subject = null, CancellationToken ct = default)
    {
        var parsed = ChannelMailParser.Parse(text, receivedAt, hint);
        var source = parsed.Source ?? hint;
        var log = new ChannelImportLog
        {
            Source = source ?? ReservationSource.HotPepper,
            ReceivedAt = receivedAt,
            Subject = Truncate(subject ?? FirstLine(text), 200),
            RawText = text.Length > 4000 ? text[..4000] : text,
            ExternalId = parsed.ExternalId,
        };

        ChannelSetting? channel = null;
        if (source is null)
        {
            Fail(log, "どの予約サイトのメールか分かりませんでした。サイトを選んでから取り込んでください。");
        }
        else if ((channel = await db.ChannelSettings.FirstOrDefaultAsync(c => c.Source == source, ct)) is not { Enabled: true })
        {
            Fail(log, $"{SlotSyncService.ChannelName(source.Value)}の連携が止まっています。設定で「つなぐ」にしてください。");
        }
        else if (parsed.Missing.Count > 0)
        {
            Fail(log, $"メールから読み取れなかった項目があります: {string.Join("・", parsed.Missing)}");
        }
        else
        {
            await ApplyAsync(parsed, source.Value, log, ct);
        }

        if (channel is not null)
        {
            if (log.Result == ImportResult.Failed)
            {
                channel.LastError = Truncate(log.Message, 300);
                channel.LastErrorAt = clock.Now;
            }
            else
            {
                channel.LastImportedAt = clock.Now;
            }
        }

        log.Resolved = log.Result is not (ImportResult.Conflict or ImportResult.Failed);
        db.ChannelImportLogs.Add(log);
        await db.SaveChangesAsync(ct);
        return log;
    }

    private async Task ApplyAsync(ParsedExternalBooking p, ReservationSource source, ChannelImportLog log, CancellationToken ct)
    {
        var existing = await db.Reservations.AsNoTracking().Include(r => r.Menu)
            .FirstOrDefaultAsync(r => r.Source == source && r.ExternalId == p.ExternalId, ct);

        switch (p.Kind)
        {
            case ExternalMailKind.Cancel:
                if (existing is null) { Fail(log, $"予約番号 {p.ExternalId} の予約は、まだ取り込まれていません。"); return; }
                if (existing.IsCancelled) { Set(log, ImportResult.Duplicate, "すでにキャンセル済みです（同じメールの取り込みは1回だけ反映します）。", existing.Id); return; }
                await booking.CancelAsync(existing.Id, ct);
                Set(log, ImportResult.Cancelled, $"{Fmt.Date(existing.StartAt)} {Fmt.Time(existing.StartAt)}〜 {existing.CustomerName} 様の予約をキャンセルにしました。", existing.Id);
                return;

            case ExternalMailKind.Change:
                if (existing is null) { Fail(log, $"予約番号 {p.ExternalId} の予約は、まだ取り込まれていません。"); return; }
                if (existing.StartAt == p.Start) { Set(log, ImportResult.Duplicate, "日時は変わっていません。", existing.Id); return; }
                var staffId = await FindStaffIdAsync(p.StaffName, ct) ?? (existing.StaffRequested ? existing.StaffId : null);
                var changed = await booking.RescheduleAsync(existing.Id, p.Start!.Value, staffId, byStaff: true, ct);
                if (!changed.Succeeded) { Conflict(log, changed.Error!, existing.Id); return; }
                Set(log, ImportResult.Changed, $"{existing.CustomerName} 様の予約を {Fmt.Date(p.Start.Value)} {Fmt.Time(p.Start.Value)}〜 に変更しました。", existing.Id);
                return;

            default:
                if (existing is not null) { Set(log, ImportResult.Duplicate, "この予約はすでに取り込み済みです。", existing.Id); return; }
                var menu = await FindMenuAsync(p, ct);
                if (menu is null) { Fail(log, $"メニュー「{p.MenuName}」に合う自社のメニューが見つかりません。メニュー名をそろえるか、手で入れてください。"); return; }
                var staff = await FindStaffIdAsync(p.StaffName, ct);
                if (p.StaffName is not null && staff is null) { Fail(log, $"スタッフ「{p.StaffName}」が見つかりません。担当の名前をそろえるか、手で入れてください。"); return; }

                var result = await booking.CreateAsync(new BookingRequest(
                    menu.Id, p.Start!.Value, p.CustomerName!, p.Phone ?? "", null,
                    JoinNote(source, p), staff, 1, source, ByStaff: true, ExternalId: p.ExternalId), ct);
                if (!result.Succeeded) { Conflict(log, result.Error!, null, menu.Name); return; }

                var r = result.Reservation!;
                Set(log, ImportResult.Imported, $"{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 {r.CustomerName} 様（{menu.Name}{(r.Staff is null ? "" : "・" + r.Staff.Name)}）を取り込みました。", r.Id);
                return;
        }
    }

    /// <summary>メニュー名で探す（完全一致 → どちらかがもう片方を含む → 所要時間が同じ）。</summary>
    private async Task<Menu?> FindMenuAsync(ParsedExternalBooking p, CancellationToken ct)
    {
        var menus = await db.Menus.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.SortOrder).ToListAsync(ct);
        var name = Squash(p.MenuName);
        if (name.Length > 0)
        {
            var hit = menus.FirstOrDefault(m => Squash(m.Name) == name)
                ?? menus.FirstOrDefault(m => name.Contains(Squash(m.Name)) || Squash(m.Name).Contains(name))
                ?? menus.OrderByDescending(m => CommonPrefix(Squash(m.Name), name)).FirstOrDefault(m => CommonPrefix(Squash(m.Name), name) >= 2);
            if (hit is not null) return hit;
        }

        return p.DurationMinutes is { } d ? menus.FirstOrDefault(m => m.DurationMinutes == d) : null;
    }

    private async Task<int?> FindStaffIdAsync(string? staffName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(staffName)) return null;
        var name = Squash(staffName);
        var staff = await db.Staff.AsNoTracking().Where(s => s.IsActive).ToListAsync(ct);
        return staff.FirstOrDefault(s => Squash(s.Name) == name || name.Contains(Squash(s.Name)) || Squash(s.Name).Contains(name)
                                         || Squash(s.Name).StartsWith(name.Length >= 2 ? name[..2] : name + "\u0000"))?.Id;
    }

    private static string JoinNote(ReservationSource source, ParsedExternalBooking p)
    {
        var parts = new List<string> { $"{SlotSyncService.ChannelName(source)}から取り込み（予約番号 {p.ExternalId}）" };
        if (p.Price is { } price) parts.Add($"先方の金額 {price:N0}円");
        if (!string.IsNullOrEmpty(p.Note)) parts.Add(p.Note);
        return string.Join(" ／ ", parts);
    }

    private void Conflict(ChannelImportLog log, string error, int? reservationId, string? menuName = null)
    {
        var why = error switch
        {
            BookingService.SlotTakenMessage or BookingService.NotEnoughSeatsMessage => "自社の予約と時間が重なっています",
            BookingService.StaffUnavailableMessage => "指名されたスタッフが、その時間は空いていません（お休み・ほかの予約）",
            BookingService.SlotUnavailableMessage => "営業時間外・休業日の予約です",
            _ => error,
        };
        Set(log, ImportResult.Conflict, $"要確認: {why}。外部サイトでは予約が確定しているので、お客さまへの連絡か、担当・時間の調整をしてください。" + (menuName is null ? "" : $"（{menuName}）"), reservationId);
    }

    private static void Fail(ChannelImportLog log, string message) => Set(log, ImportResult.Failed, message, null);

    private static void Set(ChannelImportLog log, ImportResult result, string message, int? reservationId)
    {
        log.Result = result;
        log.Message = Truncate(message, 300);
        log.ReservationId = reservationId;
    }

    private static string Squash(string? s) => BookingService.Normalize(s).Replace(" ", "").Replace("　", "").Replace("（", "(").Replace("）", ")");

    private static int CommonPrefix(string a, string b)
    {
        var n = 0;
        while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
        return n;
    }

    private static string FirstLine(string text) => text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";

    private static string Truncate(string s, int max) => s.Length > max ? s[..max] : s;
}
