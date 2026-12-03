using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Tests;

/// <summary>予約後の流れ: メール、前日のリマインド、お客さんの確認・変更・キャンセル。</summary>
public class FlowTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private static readonly DateTime Wed10 = new(2026, 12, 9, 10, 0, 0);  // 「今」の翌日

    public void Dispose() => _testDb.Dispose();

    private async Task<(AppDbContext Db, BookingService Service)> CreateAsync(string? notifyEmail = "shop@example.com")
    {
        var db = _testDb.CreateContext();
        var shop = await db.ShopSettings.FirstAsync();
        shop.NotifyEmail = notifyEmail;
        shop.StaffLabel = "講師";
        await db.SaveChangesAsync();
        return (db, _testDb.CreateBookingService(db, _testDb.CreateNotificationService(db)));
    }

    [Fact]
    public async Task 予約するとお客さんとお店に確認メールが送信箱に残る()
    {
        var (db, service) = await CreateAsync();
        await using var _ = db;

        var r = (await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "山田 花子", email: "hanako@example.com"))).Reservation!;

        var mails = await db.MailLogs.OrderBy(m => m.Id).ToListAsync();
        Assert.Equal([MailKind.Confirmation, MailKind.ShopNotice], mails.Select(m => m.Kind));
        var mail = mails[0];
        Assert.Equal("hanako@example.com", mail.To);
        Assert.Contains("ご予約を承りました", mail.Subject);
        Assert.Contains(r.Code, mail.Body);
        Assert.Contains("2026年12月9日(水) 10:00〜11:00", mail.Body);
        Assert.Contains($"https://demo.example.com/Book/Manage?code={r.Code}", mail.Body);
        Assert.Contains("前日の同じ時刻まで", mail.Body);
        Assert.False(mail.Delivered); // 送信箱モードでは実際には送らない
        Assert.Equal("shop@example.com", mails[1].To);
        Assert.Contains("090-1234-5678", mails[1].Body); // お店あてには電話番号も入る
    }

    [Fact]
    public async Task メールアドレスがなければお客さんには送らない()
    {
        var (db, service) = await CreateAsync(notifyEmail: null);
        await using var _ = db;

        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));

        Assert.Equal(0, await db.MailLogs.CountAsync());
    }

    [Fact]
    public void 担当がいればメールに呼び方と名前が入る()
    {
        var shop = new ShopSetting { ShopName = "テスト教室", StaffLabel = "講師", ChangeDeadlineHours = 24 };
        var r = new Reservation
        {
            Code = "ABCD-EFGH", CustomerName = "山田 花子", StartAt = Wed10, EndAt = Wed10.AddHours(1),
            Menu = new Menu { Name = "体験", Price = 1000 }, Staff = new Staff { Name = "森川 あおい" }, StaffRequested = true, PartySize = 2,
        };

        var mail = MailTemplates.ForCustomer(MailKind.Reminder, r, shop, "https://x/manage");

        Assert.Contains("明日のご予約", mail.Subject);
        Assert.Contains("講師　　　：森川 あおい（ご指名）", mail.Body);
        Assert.Contains("人数　　　：2名", mail.Body);
        Assert.Contains("料金　　　：2,000円", mail.Body);
        Assert.Contains(MailTemplates.DemoFooter, mail.Body);
    }

    [Fact]
    public async Task 前日のリマインドは明日の予約にだけ1回ずつ送る()
    {
        var (db, service) = await CreateAsync(notifyEmail: null);
        await using var _ = db;
        var notifications = _testDb.CreateNotificationService(db);
        var tomorrow = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "明日の人", email: "a@example.com"));
        var cancelled = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(2), "キャンセルする人", email: "b@example.com"));
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(4), "メールなし"));
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddDays(2), "あさっての人", email: "c@example.com"));
        await service.CancelAsync(cancelled.Reservation!.Id);

        var first = await notifications.SendDueRemindersAsync();
        var second = await notifications.SendDueRemindersAsync();

        Assert.Equal(1, first);
        Assert.Equal(0, second); // 二重に送らない
        var reminder = await db.MailLogs.SingleAsync(m => m.Kind == MailKind.Reminder);
        Assert.Equal("a@example.com", reminder.To);
        Assert.NotNull((await db.Reservations.FindAsync(tomorrow.Reservation!.Id))!.ReminderSentAt);
    }

    [Fact]
    public async Task 日時を変えると_自分の枠は空きとして数え_リマインドもやり直す()
    {
        var (db, service) = await CreateAsync(notifyEmail: null);
        await using var _ = db;
        var r = (await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, email: "a@example.com"))).Reservation!;
        r.ReminderSentAt = TestDb.Now;
        await db.SaveChangesAsync();

        var later = await service.RescheduleAsync(r.Id, Wed10.AddMinutes(30), null, byStaff: false); // 自分の予約と重なる時間へ

        Assert.True(later.Succeeded, later.Error);
        var saved = await db.Reservations.AsNoTracking().SingleAsync(x => x.Id == r.Id);
        Assert.Equal(Wed10.AddMinutes(30), saved.StartAt);
        Assert.Equal(Wed10.AddMinutes(90), saved.EndAt);
        Assert.Null(saved.ReminderSentAt);
        var changed = await db.MailLogs.SingleAsync(m => m.Kind == MailKind.Changed);
        Assert.Contains("変更前　　：2026年12月9日(水) 10:00〜", changed.Body);
    }

    [Fact]
    public async Task 日時の変更でも_ほかの予約とは重ならない()
    {
        var (db, service) = await CreateAsync(notifyEmail: null);
        await using var _ = db;
        var r = (await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10))).Reservation!;
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(2), "ほかの人"));

        var result = await service.RescheduleAsync(r.Id, Wed10.AddHours(2), null, byStaff: false);

        Assert.Equal(BookingService.SlotTakenMessage, result.Error);
        Assert.Equal(Wed10, (await db.Reservations.AsNoTracking().SingleAsync(x => x.Id == r.Id)).StartAt);
    }

    [Fact]
    public async Task 予約番号と電話番号が合えば確認できる_全角やハイフンなしでもよい()
    {
        var (db, service) = await CreateAsync();
        await using var _ = db;
        var r = (await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10))).Reservation!;

        var ok = await service.LookupAsync(r.Code.ToLowerInvariant(), "０９０１２３４５６７８");
        var noHyphenCode = await service.LookupAsync(r.Code.Replace("-", ""), "090-1234-5678");
        var wrong = await service.LookupAsync(r.Code, "090-0000-0000");
        var unknown = await service.LookupAsync("ZZZZ-ZZZZ", "090-1234-5678");

        Assert.Equal(LookupStatus.Ok, ok.Status);
        Assert.Equal(LookupStatus.Ok, noHyphenCode.Status);
        Assert.Equal(LookupStatus.NotFound, wrong.Status);
        Assert.Equal(LookupStatus.NotFound, unknown.Status); // 予約番号があるかどうかも分からないようにする
    }

    [Fact]
    public async Task 電話番号を続けて間違えると_正しい番号でもしばらく確認できない()
    {
        var (db, service) = await CreateAsync();
        await using var _ = db;
        var r = (await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10))).Reservation!;

        LookupResult last = null!;
        for (var i = 0; i < BookingService.MaxLookupFailures; i++) last = await service.LookupAsync(r.Code, "090-9999-9999");
        var correct = await service.LookupAsync(r.Code, "090-1234-5678");

        Assert.Equal(LookupStatus.Locked, last.Status);
        Assert.Equal(LookupStatus.Locked, correct.Status);
    }

    [Theory]
    [InlineData(24, 0, true)]    // 前日 9:00 は 25 時間前 → 変更できる
    [InlineData(24, 2, false)]   // 締め切りは前日 10:00。11:00 は過ぎている
    [InlineData(0, 24, true)]    // 締め切り 0 時間なら、開始の直前まで
    public void お客さんが自分で変更できるのは締め切りまで(int deadlineHours, int hoursAfterNow, bool expected)
    {
        var shop = new ShopSetting { ChangeDeadlineHours = deadlineHours };
        var r = new Reservation { StartAt = Wed10 };
        var now = TestDb.Now.AddHours(hoursAfterNow); // 火曜 9:00 から

        Assert.Equal(expected, BookingService.CustomerCanChange(r, shop, now));
    }

    [Fact]
    public async Task キャンセルするとお客さんにメールが届き_枠が空く()
    {
        var (db, service) = await CreateAsync(notifyEmail: null);
        await using var _ = db;
        var r = (await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, email: "a@example.com"))).Reservation!;

        Assert.True(await service.CancelAsync(r.Id));

        Assert.Contains("キャンセルを承りました", (await db.MailLogs.SingleAsync(m => m.Kind == MailKind.Cancelled)).Subject);
        Assert.True((await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "別の人"))).Succeeded);
    }
}
