using BookingManager.Models;
using BookingManager.Services;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Tests;

/// <summary>担当（指名）と定員のある予約。DB を使う。</summary>
public class StaffCapacityTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private static readonly DateTime Wed10 = new(2026, 12, 9, 10, 0, 0);

    public void Dispose() => _testDb.Dispose();

    [Fact]
    public async Task 指名なしは空いている担当に割り当て_2人いれば同じ時間に2件入る()
    {
        var a = _testDb.AddStaff("A 先生", [_testDb.Menu60Id]);
        var b = _testDb.AddStaff("B 先生", [_testDb.Menu60Id]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var first = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "一人目"));
        var second = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "二人目"));
        var third = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, "三人目"));

        Assert.True(first.Succeeded && second.Succeeded, first.Error ?? second.Error);
        Assert.Equal(new[] { a, b }.Order(), new[] { first.Reservation!.StaffId!.Value, second.Reservation!.StaffId!.Value }.Order());
        Assert.False(first.Reservation.StaffRequested);
        Assert.Equal(BookingService.SlotTakenMessage, third.Error);
    }

    [Fact]
    public async Task 指名した担当が埋まっていたら_その担当は無理と伝える()
    {
        var a = _testDb.AddStaff("A 先生", [_testDb.Menu60Id]);
        _testDb.AddStaff("B 先生", [_testDb.Menu60Id]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, staffId: a));

        var again = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, staffId: a));

        Assert.False(again.Succeeded);
        Assert.Equal(BookingService.StaffUnavailableMessage, again.Error);
    }

    [Fact]
    public async Task お休みの曜日の担当は指名できない()
    {
        var a = _testDb.AddStaff("A 先生", [_testDb.Menu60Id], DayOfWeek.Wednesday);
        _testDb.AddStaff("B 先生", [_testDb.Menu60Id]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var result = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, staffId: a));

        Assert.Equal(BookingService.StaffUnavailableMessage, result.Error);
    }

    [Fact]
    public async Task 担当できないメニューの担当は指名できない()
    {
        var a = _testDb.AddStaff("A 先生", [_testDb.Menu30Id]);
        _testDb.AddStaff("B 先生", [_testDb.Menu60Id]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var result = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, staffId: a));

        Assert.Equal(BookingService.StaffUnavailableMessage, result.Error);
    }

    [Fact]
    public async Task 指名なしは_その日の担当が少ない人に割り当てる()
    {
        var a = _testDb.AddStaff("A 先生", [_testDb.Menu60Id]);
        var b = _testDb.AddStaff("B 先生", [_testDb.Menu60Id]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, staffId: a));

        var next = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(3)));

        Assert.Equal(b, next.Reservation!.StaffId);
    }

    [Fact]
    public async Task クラスは定員まで入り_それ以上は入らない()
    {
        var menu = _testDb.AddGroupMenu(3);
        var teacher = _testDb.AddStaff("A 先生", [menu]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);

        var results = new List<BookingResult>();
        for (var i = 0; i < 4; i++) results.Add(await service.CreateAsync(_testDb.Request(menu, Wed10, $"生徒{i}")));

        Assert.Equal(3, results.Count(r => r.Succeeded));
        Assert.Equal(BookingService.SlotTakenMessage, results[3].Error);
        Assert.All(results.Where(r => r.Succeeded), r => Assert.Equal(teacher, r.Reservation!.StaffId));
    }

    [Fact]
    public async Task クラスに残り席より多い人数では入れない()
    {
        var menu = _testDb.AddGroupMenu(3);
        _testDb.AddStaff("A 先生", [menu]);
        await using var db = _testDb.CreateContext();
        var service = _testDb.CreateBookingService(db);
        await service.CreateAsync(_testDb.Request(menu, Wed10) with { PartySize = 2 });

        var tooMany = await service.CreateAsync(_testDb.Request(menu, Wed10) with { PartySize = 2 });
        var ok = await service.CreateAsync(_testDb.Request(menu, Wed10) with { PartySize = 1 });

        Assert.Equal(BookingService.NotEnoughSeatsMessage, tooMany.Error);
        Assert.True(ok.Succeeded, ok.Error);
    }

    [Theory]
    [InlineData(1, 1)]   // 担当 1 人のマンツーマン → 1 件だけ
    [InlineData(2, 2)]   // 担当 2 人 → 2 件まで
    [InlineData(-5, 5)]  // 定員 5 のクラス → 5 件まで
    public async Task 同時に10人が申し込んでも_入れる数を超えない(int staffOrCapacity, int expected)
    {
        using var fileDb = new TestDb(useFile: true);
        int menuId;
        if (staffOrCapacity > 0)
        {
            menuId = fileDb.Menu60Id;
            for (var i = 0; i < staffOrCapacity; i++) fileDb.AddStaff($"担当{i}", [menuId]);
        }
        else
        {
            menuId = fileDb.AddGroupMenu(-staffOrCapacity);
            fileDb.AddStaff("講師", [menuId]);
        }

        var tasks = Enumerable.Range(1, 10).Select(async i =>
        {
            await using var db = fileDb.CreateContext();  // リクエストごとに別の接続
            return await fileDb.CreateBookingService(db).CreateAsync(fileDb.Request(menuId, Wed10, $"お客さん{i}"));
        });
        var results = await Task.WhenAll(tasks);

        Assert.Equal(expected, results.Count(r => r.Succeeded));
        await using var check = fileDb.CreateContext();
        Assert.Equal(expected, await check.Reservations.CountAsync(r => r.Status == ReservationStatus.Confirmed));
        // 同じ担当が同じ時間に 2 件持っていない（クラスは同じ担当でよい）
        if (staffOrCapacity > 0)
        {
            Assert.Equal(expected, await check.Reservations.Select(r => r.StaffId).Distinct().CountAsync());
        }
    }

    [Fact]
    public async Task お店の人が入れる予約は_受付の締め切りを過ぎていても入る()
    {
        // 「今」を 10:00 にする。Web は 60 分前で締め切りなので、10:30 開始は Web では受けられない
        var now = TestDb.Now.Date.AddHours(10);
        var clock = new ShopClock(new FixedTimeProvider(new DateTimeOffset(now, TimeSpan.FromHours(9))), "Asia/Tokyo");
        await using var db = _testDb.CreateContext();
        var service = new BookingService(db, new AvailabilityService(db, clock), clock);
        var start = now.AddMinutes(30);

        var web = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, start));
        var phone = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, start) with { ByStaff = true, Source = ReservationSource.Phone });
        var past = await service.CreateAsync(_testDb.Request(_testDb.Menu60Id, now.AddMinutes(-30)) with { ByStaff = true });

        Assert.Equal(BookingService.SlotUnavailableMessage, web.Error);
        Assert.True(phone.Succeeded, phone.Error);
        Assert.Equal(ReservationSource.Phone, phone.Reservation!.Source);
        Assert.False(past.Succeeded); // 過ぎた時間には入れない
    }
}
