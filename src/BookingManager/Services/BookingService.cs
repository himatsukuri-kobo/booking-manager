using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Services;

/// <param name="StaffId">指名する担当（null なら指名なし）</param>
/// <param name="PartySize">人数（グループレッスンで何席使うか）</param>
/// <param name="ByStaff">お店の人が入れる予約（電話予約など）。受付の締め切りを気にしない</param>
public sealed record BookingRequest(
    int MenuId,
    DateTime StartAt,
    string CustomerName,
    string Phone,
    string? Email,
    string? Note,
    int? StaffId = null,
    int PartySize = 1,
    ReservationSource Source = ReservationSource.Web,
    bool ByStaff = false,
    string? ExternalId = null);

public sealed record BookingResult(bool Succeeded, Reservation? Reservation, string? Error)
{
    public static BookingResult Ok(Reservation r) => new(true, r, null);
    public static BookingResult Fail(string error) => new(false, null, error);
}

public enum LookupStatus
{
    Ok,
    NotFound,
    Locked,
}

public sealed record LookupResult(LookupStatus Status, Reservation? Reservation)
{
    public bool Succeeded => Status == LookupStatus.Ok;
}

/// <summary>
/// 予約の登録・変更・キャンセル。二重予約（担当の重なり・定員オーバー）は次の 2 段で防ぐ。
/// 1. アプリ内のロック（同じプロセスの同時リクエストを 1 件ずつ処理）
/// 2. 書き込みロックを取ったトランザクション（SQLite の BEGIN IMMEDIATE）の中で、空きを計算し直してから登録。
///    別のプロセスから同時に書き込まれても、片方はもう片方が終わるまで待つので、古い空き状況で登録されることはない
/// </summary>
public sealed partial class BookingService(
    AppDbContext db,
    AvailabilityService availability,
    ShopClock clock,
    NotificationService? notifications = null,
    Channels.SlotSyncService? sync = null)
{
    public const string SlotTakenMessage = "申し訳ありません。選んだ時間は、ほかの方の予約で埋まりました。別の時間を選んでください。";
    public const string SlotUnavailableMessage = "選んだ時間は予約を受け付けていません。別の時間を選んでください。";
    public const string StaffUnavailableMessage = "選んだ担当は、この時間に対応できません。別の時間か、別の担当を選んでください。";
    public const string NotEnoughSeatsMessage = "申し訳ありません。残りの席が足りません。人数を減らすか、別の時間を選んでください。";

    /// <summary>電話番号を何回間違えたら、しばらく確認を止めるか。</summary>
    public const int MaxLookupFailures = 5;
    public static readonly TimeSpan LookupLockTime = TimeSpan.FromMinutes(15);

    private static readonly SemaphoreSlim BookingLock = new(1, 1);
    private const string CodeChars = "ABCDEFGHJKMNPQRSTUVWXYZ23456789"; // 見間違えやすい I, L, O, 0, 1 は使わない

    public async Task<BookingResult> CreateAsync(BookingRequest request, CancellationToken ct = default)
    {
        var name = Normalize(request.CustomerName);
        var phone = NormalizePhone(request.Phone);
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : Normalize(request.Email);
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        if (name.Length is 0 or > 50) return BookingResult.Fail("お名前を50文字以内で入力してください。");
        // 外部の予約サイトから取り込んだ予約は、通知メールに電話番号がないこともある
        var phoneOptional = request.ExternalId is not null && phone.Length == 0;
        if (!phoneOptional && !IsValidPhone(phone)) return BookingResult.Fail("電話番号は、数字とハイフンで10〜11桁を入力してください。");
        if (email is { Length: > 100 }) return BookingResult.Fail("メールアドレスは100文字以内で入力してください。");
        if (note is { Length: > 500 }) return BookingResult.Fail("ご要望は500文字以内で入力してください。");
        if (request.PartySize < 1) return BookingResult.Fail("人数は1人以上で入力してください。");

        Reservation reservation;
        await BookingLock.WaitAsync(ct);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            var menu = await db.Menus.FirstOrDefaultAsync(m => m.Id == request.MenuId && m.IsActive, ct);
            if (menu is null) return BookingResult.Fail("選んだメニューは現在受け付けていません。");
            if (request.PartySize > 1 && request.PartySize > menu.Capacity) return BookingResult.Fail(NotEnoughSeatsMessage);
            if (request.StaffId is not null && !menu.AllowNomination && !request.ByStaff)
            {
                return BookingResult.Fail("このメニューは担当を選べません。");
            }

            var check = await CheckSlotAsync(menu, request.StartAt, request.StaffId, request.PartySize, request.ByStaff, null, ct);
            if (check.Error is not null) return BookingResult.Fail(check.Error);

            reservation = new Reservation
            {
                Code = await NewCodeAsync(ct),
                MenuId = menu.Id,
                Menu = menu,
                StaffId = check.StaffId,
                StaffRequested = request.StaffId is not null,
                PartySize = request.PartySize,
                Source = request.Source,
                ExternalId = request.ExternalId,
                StartAt = request.StartAt,
                EndAt = request.StartAt.AddMinutes(menu.DurationMinutes),
                CustomerName = name,
                Phone = phone,
                Email = email,
                Note = note,
                Status = ReservationStatus.Confirmed,
                CreatedAt = clock.Now,
            };
            db.Reservations.Add(reservation);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            BookingLock.Release();
        }

        await LoadStaffAsync(reservation, ct);
        if (sync is not null)
        {
            await sync.ReservationCreatedAsync(reservation, ct);
        }

        if (notifications is not null)
        {
            await notifications.ReservationCreatedAsync(reservation, ct);
        }

        return BookingResult.Ok(reservation);
    }

    /// <summary>
    /// 日時（と担当）を変える。変える予約そのものは「埋まっている」に数えずに空きを計算する。
    /// </summary>
    /// <param name="staffId">新しい担当（null なら指名なし。空いている人を割り当てる）</param>
    public async Task<BookingResult> RescheduleAsync(int reservationId, DateTime newStart, int? staffId, bool byStaff, CancellationToken ct = default)
    {
        Reservation r;
        DateTime oldStart;
        await BookingLock.WaitAsync(ct);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

            r = await db.Reservations.Include(x => x.Menu).FirstOrDefaultAsync(x => x.Id == reservationId, ct)
                ?? throw new InvalidOperationException("予約が見つかりません。");
            if (r.IsCancelled) return BookingResult.Fail("キャンセルされた予約は変更できません。");
            if (r.Menu is null) return BookingResult.Fail("メニューが見つかりません。");

            var check = await CheckSlotAsync(r.Menu, newStart, staffId, r.PartySize, byStaff, r.Id, ct);
            if (check.Error is not null) return BookingResult.Fail(check.Error);

            oldStart = r.StartAt;
            r.StartAt = newStart;
            r.EndAt = newStart.AddMinutes(r.Menu.DurationMinutes);
            r.StaffId = check.StaffId;
            r.StaffRequested = staffId is not null;
            r.ReminderSentAt = null; // 日にちが変わったら、もう一度前日にリマインドする
            r.UpdatedAt = clock.Now;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        finally
        {
            BookingLock.Release();
        }

        await LoadStaffAsync(r, ct);
        if (sync is not null)
        {
            await sync.ReservationChangedAsync(r, oldStart, oldStart.Add(r.EndAt - r.StartAt), ct);
        }

        if (notifications is not null)
        {
            await notifications.ReservationChangedAsync(r, oldStart, ct);
        }

        return BookingResult.Ok(r);
    }

    /// <summary>予約をキャンセルする。キャンセルした枠はすぐに空きに戻る。</summary>
    public async Task<bool> CancelAsync(int reservationId, CancellationToken ct = default)
    {
        var r = await db.Reservations.Include(x => x.Menu).Include(x => x.Staff).FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null || r.IsCancelled) return false;

        r.Status = ReservationStatus.Cancelled;
        r.CancelledAt = clock.Now;
        r.UpdatedAt = clock.Now;
        await db.SaveChangesAsync(ct);

        if (sync is not null)
        {
            await sync.ReservationCancelledAsync(r, ct);
        }

        if (notifications is not null)
        {
            await notifications.ReservationCancelledAsync(r, ct);
        }

        return true;
    }

    /// <summary>
    /// 「予約の確認・変更」の本人確認。予約番号と電話番号が合えば予約を返す。
    /// 同じ予約番号で電話番号を続けて間違えると、しばらく確認できなくする（総当たりの対策）。
    /// </summary>
    public async Task<LookupResult> LookupAsync(string? code, string? phone, CancellationToken ct = default)
    {
        var normalizedCode = Normalize(code).ToUpperInvariant().Replace(" ", "");
        if (normalizedCode.Length == 8 && !normalizedCode.Contains('-'))
        {
            normalizedCode = normalizedCode[..4] + "-" + normalizedCode[4..];
        }

        var digits = new string(NormalizePhone(phone).Where(char.IsAsciiDigit).ToArray());
        var r = await db.Reservations.Include(x => x.Menu).Include(x => x.Staff).FirstOrDefaultAsync(x => x.Code == normalizedCode, ct);
        if (r is null) return new LookupResult(LookupStatus.NotFound, null);

        var now = clock.Now;
        if (r.LookupLockedUntil is { } until && until > now) return new LookupResult(LookupStatus.Locked, null);

        var expected = new string(r.Phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 0 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(digits), Encoding.ASCII.GetBytes(expected)))
        {
            r.LookupFailures++;
            if (r.LookupFailures >= MaxLookupFailures)
            {
                r.LookupFailures = 0;
                r.LookupLockedUntil = now.Add(LookupLockTime);
            }

            await db.SaveChangesAsync(ct);
            return new LookupResult(r.LookupLockedUntil > now ? LookupStatus.Locked : LookupStatus.NotFound, null);
        }

        if (r.LookupFailures != 0 || r.LookupLockedUntil is not null)
        {
            r.LookupFailures = 0;
            r.LookupLockedUntil = null;
            await db.SaveChangesAsync(ct);
        }

        return new LookupResult(LookupStatus.Ok, r);
    }

    /// <summary>お客さんが自分で変更・キャンセルできる期限（開始の ChangeDeadlineHours 時間前）。</summary>
    public static DateTime ChangeDeadline(Reservation r, ShopSetting settings) => r.StartAt.AddHours(-settings.ChangeDeadlineHours);

    public static bool CustomerCanChange(Reservation r, ShopSetting settings, DateTime now)
        => !r.IsCancelled && now < ChangeDeadline(r, settings);

    /// <summary>全角の英数字・記号を半角にそろえ、前後の空白を取る。</summary>
    public static string Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? "" : value.Normalize(NormalizationForm.FormKC).Trim();

    /// <summary>電話番号を半角にそろえる（「０９０ー１２３４ー５６７８」も受け付ける）。</summary>
    public static string NormalizePhone(string? value)
        => Normalize(value).Replace('−', '-').Replace('ー', '-').Replace('‐', '-').Replace('―', '-').Replace(" ", "");

    public static bool IsValidPhone(string phone)
    {
        if (!PhoneChars().IsMatch(phone)) return false;
        var digits = phone.Count(char.IsAsciiDigit);
        return digits is 10 or 11;
    }

    private sealed record SlotCheck(int? StaffId, string? Error);

    /// <summary>トランザクションの中で空きを計算し直し、担当を決める。</summary>
    private async Task<SlotCheck> CheckSlotAsync(
        Menu menu, DateTime start, int? staffId, int seats, bool byStaff, int? excludeReservationId, CancellationToken ct)
    {
        var settings = await availability.GetSettingsAsync(ct);
        var date = DateOnly.FromDateTime(start);
        var schedule = await availability.GetScheduleAsync(date, ct);
        var spec = await availability.GetMenuSpecAsync(menu, ct);
        var working = await availability.GetWorkingStaffIdsAsync(date, ct);
        var booked = await availability.GetBookedItemsAsync(start.Date, start.Date.AddDays(1), excludeReservationId, ct);
        var rules = byStaff ? AvailabilityService.ToStaffRules(settings) : AvailabilityService.ToRules(settings);

        if (staffId is { } sid && spec.UsesStaff && !spec.StaffIds.Contains(sid))
        {
            return new SlotCheck(null, StaffUnavailableMessage);
        }

        var option = SlotPlanner.Find(start, schedule, spec, working, booked, rules, clock.Now, staffId);
        if (option is null)
        {
            return new SlotCheck(null, SlotUnavailableMessage);
        }

        if (!option.Available)
        {
            if (staffId is not null)
            {
                // 指名なしなら空いていたか？ → 空いていれば「その担当は無理」、埋まっていれば「埋まった」
                var any = SlotPlanner.Find(start, schedule, spec, working, booked, rules, clock.Now);
                if (any is { Available: true }) return new SlotCheck(null, StaffUnavailableMessage);
            }

            if (spec.UsesStaff && staffId is { } s && !working.Contains(s))
            {
                return new SlotCheck(null, StaffUnavailableMessage);
            }

            return new SlotCheck(null, SlotTakenMessage);
        }

        if (option.SeatsLeft is { } left && seats > left)
        {
            return new SlotCheck(null, NotEnoughSeatsMessage);
        }

        var load = booked.Where(b => b.StaffId is not null).GroupBy(b => b.StaffId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var assigned = staffId ?? SlotPlanner.PickStaff(option, load);
        return new SlotCheck(assigned, null);
    }

    private async Task LoadStaffAsync(Reservation r, CancellationToken ct)
    {
        if (r.StaffId is { } id && r.Staff is null)
        {
            r.Staff = await db.Staff.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);
        }
    }

    private async Task<string> NewCodeAsync(CancellationToken ct)
    {
        while (true)
        {
            var code = string.Create(9, 0, (span, _) =>
            {
                for (var i = 0; i < span.Length; i++)
                {
                    span[i] = i == 4 ? '-' : CodeChars[RandomNumberGenerator.GetInt32(CodeChars.Length)];
                }
            });
            if (!await db.Reservations.AnyAsync(r => r.Code == code, ct)) return code;
        }
    }

    [GeneratedRegex(@"^0[0-9-]+$")]
    private static partial Regex PhoneChars();
}
