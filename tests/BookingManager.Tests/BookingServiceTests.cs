using BookingManager.Models;
using BookingManager.Services;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Tests;

public class BookingServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private static readonly DateTime Wed10 = new(2026, 12, 9, 10, 0, 0);  // 水曜 10:00

    public void Dispose() => _testDb.Dispose();

    [Fact]
    public async Task 空いている枠なら予約できる()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var result = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));

        Assert.True(result.Succeeded, result.Error);
        var saved = await db.Reservations.SingleAsync();
        Assert.Equal(Wed10, saved.StartAt);
        Assert.Equal(Wed10.AddMinutes(60), saved.EndAt);
        Assert.Equal(ReservationStatus.Confirmed, saved.Status);
        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}$", saved.Code);
    }

    [Fact]
    public async Task 同じ枠に2回目の予約はできない()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var first = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "一人目"));
        var second = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "二人目"));

        Assert.True(first.Succeeded);
        Assert.False(second.Succeeded);
        Assert.Equal(BookingService.SlotTakenMessage, second.Error);
        Assert.Equal(1, await db.Reservations.CountAsync());
    }

    [Theory]
    [InlineData(10, 0, 30)]   // 同じ開始時刻の短いメニュー
    [InlineData(10, 30, 30)]  // 10:30〜11:00 は 10:00〜11:00 の途中
    [InlineData(10, 30, 60)]  // 10:30〜11:30 は後ろ半分が重なる
    public async Task 時間が一部でも重なる予約はできない(int hour, int minute, int duration)
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));

        var menuId = duration switch { 30 => _testDb.Menu30Id, 60 => _testDb.Menu60Id, _ => _testDb.Menu90Id };
        var result = await service.CreateAsync(_testDb.Request(menuId, Wed10.Date.AddHours(hour).AddMinutes(minute)));

        Assert.False(result.Succeeded);
        Assert.Equal(1, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task 長いメニューが後ろの予約にかかるときもできない()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(_testDb.Menu30Id, Wed10.AddHours(1)));  // 11:00〜11:30

        // 10:00〜11:30 の 90 分コースは 11:00〜 の予約とぶつかる
        var result = await service.CreateAsync(_testDb.Request(_testDb.Menu90Id, Wed10));

        Assert.False(result.Succeeded);
        Assert.Equal(BookingService.SlotTakenMessage, result.Error);
    }

    [Fact]
    public async Task 前後に接するだけの予約はできる()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(1)));  // 11:00〜12:00

        var before = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));            // 10:00〜11:00
        var after = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(2))); // 12:00〜13:00

        Assert.True(before.Succeeded, before.Error);
        Assert.True(after.Succeeded, after.Error);
    }

    [Fact]
    public async Task キャンセルした枠は空きに戻り_また予約できる()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        var first = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));

        Assert.True(await service.CancelAsync(first.Reservation!.Id));
        var again = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "別の人"));

        Assert.True(again.Succeeded, again.Error);
        Assert.Equal(2, await db.Reservations.CountAsync());
        Assert.False(await service.CancelAsync(first.Reservation.Id)); // 2 回目のキャンセルは何もしない
    }

    [Fact]
    public async Task 同時にたくさん申し込まれても_同じ枠には1件しか入らない()
    {
        using var fileDb = new TestDb(useFile: true);

        var tasks = Enumerable.Range(1, 10).Select(async i =>
        {
            await using var db = fileDb.CreateContext();  // リクエストごとに別の接続
            var service = fileDb.CreateBookingService(db);
            return await service.CreateAsync(fileDb.Request(fileDb.Menu60Id, Wed10, $"お客さん{i}"));
        });
        var results = await Task.WhenAll(tasks);

        Assert.Single(results, r => r.Succeeded);
        Assert.All(results.Where(r => !r.Succeeded), r => Assert.Equal(BookingService.SlotTakenMessage, r.Error));
        await using var check = fileDb.CreateContext();
        Assert.Equal(1, await check.Reservations.CountAsync());
    }

    [Fact]
    public async Task 定休日と臨時休業日には予約できない()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var monday = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, new DateTime(2026, 12, 14, 10, 0, 0)));
        var holiday = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, new DateTime(2026, 12, 10, 10, 0, 0)));

        Assert.Equal(BookingService.SlotUnavailableMessage, monday.Error);
        Assert.Equal(BookingService.SlotUnavailableMessage, holiday.Error);
    }

    [Fact]
    public async Task 締め切りを過ぎた枠_営業時間外_刻みに合わない時刻は予約できない()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        var today = TestDb.Now.Date; // 火曜 9:00 が「今」

        Assert.False((await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, today.AddHours(9).AddMinutes(30)))).Succeeded); // 開店前
        Assert.True((await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, today.AddHours(10)))).Succeeded);                 // 1 時間後なのでぎりぎり OK
        Assert.False((await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, today.AddHours(17).AddMinutes(30)))).Succeeded); // 閉店を過ぎる
        Assert.False((await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, today.AddHours(14).AddMinutes(10)))).Succeeded); // 30 分刻みでない
    }

    [Fact]
    public async Task 受付を止めたメニューは予約できない()
    {
        await using var db = _testDb.CreateContext();
        var menu = await db.Menus.FindAsync(_testDb.Menu60Id);
        menu!.IsActive = false;
        await db.SaveChangesAsync();
        var service = _testDb.CreateBookingService(db);

        var result = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));

        Assert.False(result.Succeeded);
        Assert.Contains("メニュー", result.Error);
    }

    [Theory]
    [InlineData("", "090-1234-5678", "お名前")]
    [InlineData("山田 花子", "12345", "電話番号")]
    [InlineData("山田 花子", "090-1234-5678-9999", "電話番号")]
    [InlineData("山田 花子", "abc-defg-hijk", "電話番号")]
    public async Task 入力が正しくないと予約できない(string name, string phone, string expectedWord)
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var result = await service.CreateAsync(new BookingRequest(_testDb.Menu60Id, Wed10, name, phone, null, null));

        Assert.False(result.Succeeded);
        Assert.Contains(expectedWord, result.Error);
        Assert.Equal(0, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task 全角の電話番号や名前の空白は_そろえて保存する()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var result = await service.CreateAsync(new BookingRequest(_testDb.Menu60Id, Wed10, "　山田 花子　", "０９０ー１２３４ー５６７８", " ", null));

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("山田 花子", result.Reservation!.CustomerName);
        Assert.Equal("090-1234-5678", result.Reservation.Phone);
        Assert.Null(result.Reservation.Email);
    }

    [Theory]
    [InlineData("090-1234-5678", true)]
    [InlineData("09012345678", true)]
    [InlineData("03-1234-5678", true)]
    [InlineData("0312345678", true)]
    [InlineData("1234567890", false)]   // 0 から始まらない
    [InlineData("090-123-456", false)]  // 桁が足りない
    [InlineData("090-1234-56789", false)] // 桁が多い
    public void 電話番号のチェック(string phone, bool expected)
    {
        Assert.Equal(expected, BookingService.IsValidPhone(phone));
    }

    [Fact]
    public async Task 空き状況_予約済みの枠は満席として出る()
    {
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));
        var availability = new AvailabilityService(db, _testDb.Clock);
        var menu = await db.Menus.FindAsync(_testDb.Menu60Id);

        var slots = await availability.GetSlotsAsync(menu!, DateOnly.FromDateTime(Wed10));
        var days = await availability.GetDaysAsync(menu!, 7);

        Assert.False(slots.Single(s => s.Start == Wed10).Available);
        Assert.True(slots.Single(s => s.Start == Wed10.AddHours(1)).Available);
        Assert.Equal("休", days.Single(d => d.Date == new DateOnly(2026, 12, 10)).Mark);  // 臨時休業日
        Assert.Equal("休", days.Single(d => d.Date == new DateOnly(2026, 12, 14)).Mark);  // 月曜定休 → 7 日分には入らない
    }
}
