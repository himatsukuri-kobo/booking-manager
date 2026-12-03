using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using BookingManager.Services.Channels;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Tests;

/// <summary>外部の予約サイト（ホットペッパービューティー・楽天ビューティ）: 通知メールの読み取り・取り込み・枠の同期・集計。</summary>
public class ChannelTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private static readonly DateTime Wed10 = new(2026, 12, 9, 10, 0, 0);

    public void Dispose() => _testDb.Dispose();

    // ---------- 読み取り（DB なし） ----------

    [Fact]
    public void ホットペッパーの通知メールを読める()
    {
        var mail = ChannelMailSamples.Build(ReservationSource.HotPepper, ExternalMailKind.New, "BE12345678", Wed10, "カット", 4800, "山田 花子", "佐伯 れん", "テスト店");

        var p = ChannelMailParser.Parse(mail.Text, TestDb.Now);

        Assert.Equal(ExternalMailKind.New, p.Kind);
        Assert.Equal(ReservationSource.HotPepper, p.Source);
        Assert.Equal("BE12345678", p.ExternalId);
        Assert.Equal(Wed10, p.Start);
        Assert.Equal("カット", p.MenuName);
        Assert.Equal("佐伯 れん", p.StaffName);
        Assert.Equal("山田 花子", p.CustomerName); // 「（デモ）様」を外す
        Assert.Equal(4800, p.Price);
        Assert.Empty(p.Missing);
    }

    [Fact]
    public void 楽天ビューティの通知メールを読める_指名なしは担当なし()
    {
        var mail = ChannelMailSamples.Build(ReservationSource.Rakuten, ExternalMailKind.New, "RB-123456", Wed10, "カット＋カラー", 10800, "佐藤 美咲", null, "テスト店");

        var p = ChannelMailParser.Parse(mail.Text, TestDb.Now);

        Assert.Equal(ReservationSource.Rakuten, p.Source);
        Assert.Equal("RB-123456", p.ExternalId);
        Assert.Equal(Wed10, p.Start);
        Assert.Null(p.StaffName);
        Assert.Equal("佐藤 美咲", p.CustomerName);
    }

    [Theory]
    [InlineData("予約番号：A001\n来店日時：2026/12/09 10:00\nお名前：山田 花子様")]
    [InlineData("【予約番号】A001\n【ご来店日時】2026年12月9日（水）10:00〜11:00\n【お客様名】山田 花子（ヤマダ ハナコ）様")]
    [InlineData("■予約番号 A001\n■来店日時 12月9日(水) 10:00\n■氏名 山田 花子 様")]
    [InlineData("予約番号:A001\n予約日時:２０２６年１２月９日 １０：００\nお客様名:山田　花子")]  // 全角
    public void 書き方が違っても項目名で読める(string text)
    {
        var p = ChannelMailParser.Parse(text, TestDb.Now, ReservationSource.HotPepper);

        Assert.Equal("A001", p.ExternalId);
        Assert.Equal(Wed10, p.Start);
        Assert.StartsWith("山田", p.CustomerName);
        Assert.Empty(p.Missing);
    }

    [Fact]
    public void 年がない日付は_受け取った日から見て近い未来にする()
    {
        var p = ChannelMailParser.Parse("予約番号：A\n来店日時：1月5日 10:00\nお名前：山田", new DateTime(2026, 12, 20, 9, 0, 0), ReservationSource.HotPepper);
        Assert.Equal(new DateTime(2027, 1, 5, 10, 0, 0), p.Start);
    }

    [Fact]
    public void キャンセルと変更のメールを見分ける()
    {
        var cancel = ChannelMailSamples.Build(ReservationSource.HotPepper, ExternalMailKind.Cancel, "BE1", Wed10, "カット", 4800, "山田", null, "店");
        var change = ChannelMailSamples.Build(ReservationSource.Rakuten, ExternalMailKind.Change, "RB-1", Wed10, "カット", 4800, "山田", null, "店", Wed10.AddHours(3));

        Assert.Equal(ExternalMailKind.Cancel, ChannelMailParser.Parse(cancel.Text, TestDb.Now).Kind);
        var p = ChannelMailParser.Parse(change.Text, TestDb.Now);
        Assert.Equal(ExternalMailKind.Change, p.Kind);
        Assert.Equal(Wed10.AddHours(3), p.Start); // 変更後の日時を使う
    }

    [Fact]
    public void 足りない項目を教える()
    {
        var p = ChannelMailParser.Parse("ホットペッパービューティー\nメニュー：カット", TestDb.Now);
        Assert.Contains("予約番号", p.Missing);
        Assert.Contains("来店日時", p.Missing);
    }

    // ---------- 取り込み（DB あり） ----------

    private async Task<(AppDbContext Db, ExternalImportService Importer, int StaffA, int StaffB)> SetupAsync(
        ChannelCloseMode hpbClose = ChannelCloseMode.Manual, bool rakutenEnabled = true)
    {
        var a = _testDb.AddStaff("佐伯 れん", [_testDb.Menu60Id, _testDb.Menu30Id]);
        var b = _testDb.AddStaff("水野 さき", [_testDb.Menu60Id, _testDb.Menu30Id]);
        var db = _testDb.CreateContext();
        var menu = await db.Menus.FindAsync(_testDb.Menu60Id);
        menu!.Name = "カット";
        db.ChannelSettings.AddRange(
            new ChannelSetting { Source = ReservationSource.HotPepper, Enabled = true, CloseMode = hpbClose, CommissionPercent = 10 },
            new ChannelSetting { Source = ReservationSource.Rakuten, Enabled = rakutenEnabled, CloseMode = ChannelCloseMode.Simulated, CommissionPercent = 5 });
        await db.SaveChangesAsync();
        var sync = new SlotSyncService(db, _testDb.Clock);
        var booking = new BookingService(db, new AvailabilityService(db, _testDb.Clock), _testDb.Clock, null, sync);
        return (db, new ExternalImportService(db, booking, _testDb.Clock), a, b);
    }

    private static string Mail(ReservationSource s, ExternalMailKind kind, string id, DateTime start, string? staff = null, DateTime? newStart = null, string menu = "カット")
        => ChannelMailSamples.Build(s, kind, id, start, menu, 4800, "山田 花子", staff, "テスト店", newStart).Text;

    [Fact]
    public async Task 新しい予約を取り込むと_台帳に入り_指名した担当になる()
    {
        var (db, importer, a, _) = await SetupAsync();
        await using var _ = db;

        var log = await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10, "佐伯 れん"), TestDb.Now);

        Assert.Equal(ImportResult.Imported, log.Result);
        var r = await db.Reservations.SingleAsync();
        Assert.Equal(ReservationSource.HotPepper, r.Source);
        Assert.Equal("BE1", r.ExternalId);
        Assert.Equal(Wed10, r.StartAt);
        Assert.Equal(a, r.StaffId);
        Assert.True(r.StaffRequested);
        Assert.Equal("", r.Phone); // 通知メールに電話番号がなくても取り込める
        Assert.True((await db.ChannelSettings.SingleAsync(c => c.Source == ReservationSource.HotPepper)).LastImportedAt is not null);
    }

    [Fact]
    public async Task 同じメールを2回取り込んでも1件だけ()
    {
        var (db, importer, _, _) = await SetupAsync();
        await using var _ = db;
        var text = Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10);

        await importer.ImportAsync(text, TestDb.Now);
        var second = await importer.ImportAsync(text, TestDb.Now);

        Assert.Equal(ImportResult.Duplicate, second.Result);
        Assert.Equal(1, await db.Reservations.CountAsync());
    }

    [Fact]
    public async Task 取り込んだ予約は_自社サイトの空きからも消える()
    {
        var (db, importer, _, _) = await SetupAsync();
        await using var _ = db;
        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10, "佐伯 れん"), TestDb.Now);
        await importer.ImportAsync(Mail(ReservationSource.Rakuten, ExternalMailKind.New, "RB-1", Wed10, "水野 さき"), TestDb.Now);

        var menu = await db.Menus.FindAsync(_testDb.Menu60Id);
        var slot = (await new AvailabilityService(db, _testDb.Clock).GetSlotsAsync(menu!, DateOnly.FromDateTime(Wed10))).Single(s => s.Start == Wed10);

        Assert.False(slot.Available); // 2人とも外部サイトの予約で埋まった
    }

    [Fact]
    public async Task 自社の予約と重なる外部の予約は_要確認として残す()
    {
        var (db, importer, a, _) = await SetupAsync();
        await using var _ = db;
        var booking = _testDb.CreateBookingService(db);
        await booking.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10, staffId: a));

        var log = await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10, "佐伯 れん"), TestDb.Now);

        Assert.Equal(ImportResult.Conflict, log.Result);
        Assert.False(log.Resolved);
        Assert.Contains("要確認", log.Message);
        Assert.Equal(1, await db.Reservations.CountAsync()); // 台帳には入れない
    }

    [Fact]
    public async Task キャンセルのメールで_取り込んだ予約がキャンセルになる()
    {
        var (db, importer, _, _) = await SetupAsync();
        await using var _ = db;
        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10), TestDb.Now);

        var log = await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.Cancel, "BE1", Wed10), TestDb.Now);
        var again = await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.Cancel, "BE1", Wed10), TestDb.Now);

        Assert.Equal(ImportResult.Cancelled, log.Result);
        Assert.Equal(ImportResult.Duplicate, again.Result);
        Assert.True((await db.Reservations.AsNoTracking().SingleAsync()).IsCancelled);
    }

    [Fact]
    public async Task 変更のメールで_取り込んだ予約の日時が変わる()
    {
        var (db, importer, _, _) = await SetupAsync();
        await using var _ = db;
        await importer.ImportAsync(Mail(ReservationSource.Rakuten, ExternalMailKind.New, "RB-1", Wed10), TestDb.Now);

        var log = await importer.ImportAsync(Mail(ReservationSource.Rakuten, ExternalMailKind.Change, "RB-1", Wed10, newStart: Wed10.AddHours(4)), TestDb.Now);

        Assert.Equal(ImportResult.Changed, log.Result);
        Assert.Equal(Wed10.AddHours(4), (await db.Reservations.AsNoTracking().SingleAsync()).StartAt);
    }

    [Fact]
    public async Task 止めている経路や_合うメニューがないメールは取り込まない()
    {
        var (db, importer, _, _) = await SetupAsync(rakutenEnabled: false);
        await using var _ = db;

        var off = await importer.ImportAsync(Mail(ReservationSource.Rakuten, ExternalMailKind.New, "RB-1", Wed10), TestDb.Now);
        var noMenu = await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10, menu: "ネイル"), TestDb.Now);

        Assert.Equal(ImportResult.Failed, off.Result);
        Assert.Contains("止まって", off.Message);
        Assert.Equal(ImportResult.Failed, noMenu.Result);
        Assert.Contains("メニュー", noMenu.Message);
        Assert.Equal(0, await db.Reservations.CountAsync());
    }

    // ---------- 枠の同期 ----------

    [Fact]
    public async Task 自社サイトで予約が入ると_つないでいる外部サイトそれぞれに閉じる枠ができる()
    {
        var (db, _, _, _) = await SetupAsync(hpbClose: ChannelCloseMode.Manual);
        await using var _ = db;
        var booking = new BookingService(db, new AvailabilityService(db, _testDb.Clock), _testDb.Clock, null, new SlotSyncService(db, _testDb.Clock));

        var r = (await booking.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10))).Reservation!;

        var tasks = await db.SlotSyncTasks.OrderBy(t => t.Channel).ToListAsync();
        Assert.Equal(2, tasks.Count);
        Assert.All(tasks, t => Assert.Equal(SyncAction.Close, t.Action));
        Assert.Equal(SyncStatus.Pending, tasks.Single(t => t.Channel == ReservationSource.HotPepper).Status);    // 手作業
        Assert.Equal(SyncStatus.Simulated, tasks.Single(t => t.Channel == ReservationSource.Rakuten).Status);    // デモで自動
        Assert.All(tasks, t => Assert.Equal(r.Id, t.ReservationId));
    }

    [Fact]
    public async Task 外部サイトの予約は_そのサイト以外にだけ閉じる枠ができ_キャンセルで開ける枠ができる()
    {
        var (db, importer, _, _) = await SetupAsync();
        await using var _ = db;

        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10), TestDb.Now);
        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.Cancel, "BE1", Wed10), TestDb.Now);

        var tasks = await db.SlotSyncTasks.OrderBy(t => t.Id).ToListAsync();
        Assert.All(tasks, t => Assert.Equal(ReservationSource.Rakuten, t.Channel));
        Assert.Equal([SyncAction.Close, SyncAction.Open], tasks.Select(t => t.Action));
    }

    [Fact]
    public async Task 閉じる枠を済みにできる()
    {
        var (db, _, _, _) = await SetupAsync();
        await using var _ = db;
        var sync = new SlotSyncService(db, _testDb.Clock);
        var booking = new BookingService(db, new AvailabilityService(db, _testDb.Clock), _testDb.Clock, null, sync);
        await booking.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10));
        var task = await db.SlotSyncTasks.SingleAsync(t => t.Status == SyncStatus.Pending);

        Assert.True(await sync.MarkDoneAsync(task.Id));
        Assert.False(await sync.MarkDoneAsync(task.Id));
        Assert.Equal(SyncStatus.Done, (await db.SlotSyncTasks.AsNoTracking().SingleAsync(t => t.Id == task.Id)).Status);
    }

    // ---------- 集計 ----------

    [Fact]
    public async Task 経路ごとに件数_売上_手数料の目安を出す()
    {
        var (db, importer, _, _) = await SetupAsync();
        await using var _ = db;
        var booking = _testDb.CreateBookingService(db);
        await booking.CreateAsync(_testDb.Request(_testDb.Menu60Id, Wed10.AddHours(2)));                                    // Web 3,000円
        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE1", Wed10), TestDb.Now);      // HPB 3,000円
        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.New, "BE2", Wed10.AddHours(4)), TestDb.Now);
        await importer.ImportAsync(Mail(ReservationSource.HotPepper, ExternalMailKind.Cancel, "BE2", Wed10.AddHours(4)), TestDb.Now);

        var rows = await new ChannelReport(db).MonthAsync(2026, 12);

        var web = rows.Single(r => r.Source == ReservationSource.Web);
        var hpb = rows.Single(r => r.Source == ReservationSource.HotPepper);
        Assert.Equal((1, 3000, 0), (web.Count, web.Sales, web.Commission));
        Assert.Equal((1, 1, 3000), (hpb.Count, hpb.Cancelled, hpb.Sales));
        Assert.Equal(300, hpb.Commission);   // 10%
        Assert.Equal(2700, hpb.Net);
    }
}
