using BookingManager.Data;
using BookingManager.Models;
using BookingManager.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Tests;

/// <summary>「今」を自由に決められる TimeProvider。</summary>
public sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public DateTimeOffset UtcNow { get; set; } = utcNow;
    public override DateTimeOffset GetUtcNow() => UtcNow;
}

/// <summary>
/// テスト用の SQLite データベース。本物と同じマイグレーションを当てる。
/// 既定はメモリ上、ファイルを指定すると複数の接続から同時に使える（同時予約のテスト用）。
/// </summary>
public sealed class TestDb : IDisposable
{
    /// <summary>テストでの「今」: 2026-12-08（火）9:00（日本時間）。</summary>
    public static readonly DateTime Now = new(2026, 12, 8, 9, 0, 0);

    private readonly SqliteConnection? _keepAlive;
    private readonly string _connectionString;
    private readonly string? _filePath;

    public ShopClock Clock { get; }
    public int Menu60Id { get; private set; }
    public int Menu30Id { get; private set; }
    public int Menu90Id { get; private set; }

    /// <param name="seed">false なら、マイグレーションだけ当てた空の DB（業種プリセットのテスト用）</param>
    public TestDb(bool useFile = false, bool seed = true)
    {
        if (useFile)
        {
            _filePath = Path.Combine(Path.GetTempPath(), $"booking-test-{Guid.NewGuid():N}.db");
            _connectionString = $"Data Source={_filePath};Pooling=False";
        }
        else
        {
            _connectionString = $"Data Source=test-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
            _keepAlive = new SqliteConnection(_connectionString);
            _keepAlive.Open();
        }

        var utc = new DateTimeOffset(Now, TimeSpan.FromHours(9));
        Clock = new ShopClock(new FixedTimeProvider(utc), "Asia/Tokyo");

        using var db = CreateContext();
        db.Database.Migrate();
        if (seed) Seed(db);
    }

    public AppDbContext CreateContext()
        => new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connectionString).Options);

    public BookingService CreateBookingService(AppDbContext db, NotificationService? notifications = null)
        => new(db, new AvailabilityService(db, Clock), Clock, notifications);

    /// <summary>送信箱モードのメール送信（実際には送らず MailLogs に残す）。</summary>
    public NotificationService CreateNotificationService(AppDbContext db)
        => new(db, new AvailabilityService(db, Clock), new OutboxMailTransport(),
            Microsoft.Extensions.Options.Options.Create(new MailOptions { PublicBaseUrl = "https://demo.example.com" }),
            Clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<NotificationService>.Instance);

    /// <summary>担当を足す（menuIds のメニューを担当できる）。</summary>
    public int AddStaff(string name, int[] menuIds, params DayOfWeek[] offDays)
    {
        using var db = CreateContext();
        var staff = new Staff { Name = name, SortOrder = db.Staff.Count() + 1 };
        foreach (var d in offDays) staff.SetOff(d, true);
        staff.Menus.AddRange(db.Menus.Where(m => menuIds.Contains(m.Id)).ToList());
        db.Staff.Add(staff);
        db.SaveChanges();
        return staff.Id;
    }

    /// <summary>グループレッスンのメニューを足す。</summary>
    public int AddGroupMenu(int capacity, string? fixedStarts = null)
    {
        using var db = CreateContext();
        var menu = new Menu { Name = $"グループ{capacity}", DurationMinutes = 60, Price = 2000, Capacity = capacity, AllowNomination = false, FixedStartTimes = fixedStarts };
        db.Menus.Add(menu);
        db.SaveChanges();
        return menu.Id;
    }

    public BookingRequest Request(int menuId, DateTime start, string name = "テスト 太郎", int? staffId = null, string? email = null)
        => new(menuId, start, name, "090-1234-5678", email, null, staffId);

    private void Seed(AppDbContext db)
    {
        db.ShopSettings.Add(new ShopSetting
        {
            ShopName = "テスト教室",
            SlotIntervalMinutes = 30,
            BookingLeadMinutes = 60,
            MaxDaysAhead = 30,
        });

        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            db.BusinessHours.Add(day == DayOfWeek.Monday
                ? new BusinessHour { DayOfWeek = day, IsClosed = true }
                : new BusinessHour { DayOfWeek = day, OpenTime = new(10, 0), CloseTime = new(18, 0) });
        }

        var m60 = new Menu { Name = "60分", DurationMinutes = 60, Price = 3000 };
        var m30 = new Menu { Name = "30分", DurationMinutes = 30, Price = 1500 };
        var m90 = new Menu { Name = "90分", DurationMinutes = 90, Price = 5000 };
        db.Menus.AddRange(m60, m30, m90);
        db.Holidays.Add(new Holiday { Date = new DateOnly(2026, 12, 10), Note = "研修" });
        db.SaveChanges();

        Menu60Id = m60.Id;
        Menu30Id = m30.Id;
        Menu90Id = m90.Id;
    }

    public void Dispose()
    {
        _keepAlive?.Dispose();
        if (_filePath is not null)
        {
            SqliteConnection.ClearAllPools();
            foreach (var f in new[] { _filePath, _filePath + "-wal", _filePath + "-shm" })
            {
                try { File.Delete(f); } catch (IOException) { }
            }
        }
    }
}
