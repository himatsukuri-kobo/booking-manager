using BookingManager.Models;
using BookingManager.Services;
using BookingManager.Services.Channels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Data;

/// <summary>
/// 初回起動時に入れる架空のサンプルデータ。業種プリセット（Shop:Preset）ごとに中身が変わる。
/// お店の名前・お客さんの名前・電話番号・メールアドレスはすべて架空。
/// </summary>
public static class SeedData
{
    public const string DefaultAdminEmail = "admin@example.com";
    public const string DefaultAdminPassword = "Demo-2026!";

    private static readonly string[] SampleNames =
    [
        "佐藤 美咲", "鈴木 健太", "高橋 由美", "田中 翔", "伊藤 さくら", "渡辺 大輔", "山本 真由",
        "中村 拓也", "小林 彩", "加藤 恵", "吉田 悠斗", "山田 花子", "松本 亜美", "井上 陽菜",
        "木村 結衣", "林 直樹", "清水 さやか", "山口 蓮",
    ];

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration config)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var clock = services.GetRequiredService<ShopClock>();

        await db.Database.MigrateAsync();
        await SeedAdminAsync(services, config);

        if (await db.ShopSettings.AnyAsync())
        {
            return;
        }

        var preset = ShopPresets.Get(config["Shop:Preset"] ?? ShopPresets.DefaultKey);
        await ApplyPresetAsync(db, preset, clock, config["Mail:PublicBaseUrl"] ?? "http://localhost:5224");
    }

    /// <summary>空の DB に、プリセットのお店・営業時間・担当・メニュー・サンプルの予約を入れる。</summary>
    public static async Task ApplyPresetAsync(AppDbContext db, ShopPreset preset, ShopClock clock, string publicBaseUrl, bool withReservations = true)
    {
        db.ShopSettings.Add(preset.Shop);

        foreach (var (day, open, close) in preset.Hours)
        {
            db.BusinessHours.Add(open is null || close is null
                ? new BusinessHour { DayOfWeek = day, IsClosed = true }
                : new BusinessHour { DayOfWeek = day, OpenTime = open.Value, CloseTime = close.Value });
        }

        var menus = preset.Menus.Select((m, i) => new Menu
        {
            Name = m.Name,
            Description = m.Description,
            DurationMinutes = m.DurationMinutes,
            Price = m.Price,
            Capacity = m.Capacity,
            AllowNomination = m.AllowNomination,
            FixedStartTimes = m.FixedStartTimes,
            ImagePath = m.Image is null ? null : $"/images/{preset.Shop.Theme}/{m.Image}",
            SortOrder = i + 1,
        }).ToList();
        var menuByKey = preset.Menus.Select((m, i) => (m.Key, Menu: menus[i])).ToDictionary(x => x.Key, x => x.Menu);
        db.Menus.AddRange(menus);

        var sort = 1;
        foreach (var s in preset.Staff)
        {
            var staff = new Staff { Name = s.Name, Role = s.Role, Bio = s.Bio, Color = s.Color, SortOrder = sort++ };
            foreach (var d in s.OffDays) staff.SetOff(d, true);
            staff.Menus.AddRange(s.MenuKeys.Select(k => menuByKey[k]));
            db.Staff.Add(staff);
        }

        var today = clock.Today;
        var newYearEve = new DateOnly(today.Month == 1 && today.Day <= 3 ? today.Year - 1 : today.Year, 12, 29);
        for (var i = 0; i < 6; i++)
        {
            db.Holidays.Add(new Holiday { Date = newYearEve.AddDays(i), Note = "年末年始のお休み" });
        }

        // 外部の予約サイトとの連携（美容室・整体院はつないだ状態。手数料はデモの仮の値）
        db.ChannelSettings.AddRange(
            new ChannelSetting
            {
                Source = ReservationSource.HotPepper, Enabled = preset.UseChannels, ImportMode = ChannelImportMode.Paste,
                CloseMode = ChannelCloseMode.Manual, CommissionPercent = preset.UseChannels ? 2.0 : 0, SenderFilter = "hotpepper",
            },
            new ChannelSetting
            {
                Source = ReservationSource.Rakuten, Enabled = preset.UseChannels, ImportMode = ChannelImportMode.Paste,
                CloseMode = ChannelCloseMode.Simulated, CommissionPercent = preset.UseChannels ? 3.0 : 0, SenderFilter = "rakuten",
            });

        await db.SaveChangesAsync();
        if (withReservations)
        {
            await SeedReservationsAsync(db, clock, preset, menus, publicBaseUrl);
        }
    }

    private static async Task SeedAdminAsync(IServiceProvider services, IConfiguration config)
    {
        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        var email = config["Admin:Email"] ?? DefaultAdminEmail;
        if (await users.FindByEmailAsync(email) is not null)
        {
            return;
        }

        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        var result = await users.CreateAsync(user, config["Admin:Password"] ?? DefaultAdminPassword);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("管理者ユーザーを作れませんでした: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }

    /// <summary>
    /// 今日の前後（1週間前〜2週間後）に、担当・定員を守ってサンプルの予約を入れる。
    /// 実際の予約と同じ SlotPlanner で空きを計算するので、二重予約や定員オーバーにはならない。
    /// </summary>
    private static async Task SeedReservationsAsync(AppDbContext db, ShopClock clock, ShopPreset preset, List<Menu> menus, string publicBaseUrl)
    {
        var random = new Random(20261203); // 毎回同じ並びになるよう固定
        var today = clock.Today;
        var now = clock.Now;
        var shop = preset.Shop;
        var hours = await db.BusinessHours.ToDictionaryAsync(h => h.DayOfWeek);
        var holidays = (await db.Holidays.Select(h => h.Date).ToListAsync()).ToHashSet();
        var staff = await db.Staff.Include(s => s.Menus).OrderBy(s => s.SortOrder).ToListAsync();
        var staffById = staff.ToDictionary(s => s.Id);
        var specs = menus.ToDictionary(m => m.Id, m => new MenuSpec(
            m.Id, m.DurationMinutes, m.Capacity,
            staff.Where(s => s.Menus.Any(x => x.Id == m.Id)).Select(s => s.Id).ToList(),
            m.ParseFixedStartTimes()));
        var rules = new SlotRules(shop.SlotIntervalMinutes, 0, 3650);
        var booked = new List<BookedItem>();
        var reservations = new List<Reservation>();
        var count = 0;

        for (var d = today.AddDays(-7); d <= today.AddDays(14); d = d.AddDays(1))
        {
            var h = hours[d.DayOfWeek];
            if (h.IsClosed || holidays.Contains(d)) continue;

            var schedule = new DaySchedule(true, h.OpenTime, h.CloseTime);
            var working = staff.Where(s => !s.IsOffOn(d.DayOfWeek)).Select(s => s.Id).ToHashSet();
            // 先の日ほど少なめに（まだ埋まっていない感じを出す）
            var daysAhead = d.DayNumber - today.DayNumber;
            var perDay = random.Next(preset.ReservationsPerDay.Min, preset.ReservationsPerDay.Max + 1) - Math.Max(0, daysAhead / 3);

            for (var i = 0; i < perDay * 3 && reservations.Count(r => DateOnly.FromDateTime(r.StartAt) == d) < perDay; i++)
            {
                var menu = menus[random.Next(menus.Count)];
                // 過去の日にも入れたいので、「今」をその日の 0 時として計算する
                var options = SlotPlanner.GetOptions(d, schedule, specs[menu.Id], working, booked, rules, d.ToDateTime(TimeOnly.MinValue))
                    .Where(o => o.Available).ToList();
                if (options.Count == 0) continue;

                var option = options[random.Next(options.Count)];
                var requested = menu.AllowNomination && option.FreeStaff.Count > 1 && random.Next(2) == 0;
                var load = booked.Where(b => b.StaffId is not null && DateOnly.FromDateTime(b.Start) == d)
                    .GroupBy(b => b.StaffId!.Value).ToDictionary(g => g.Key, g => g.Count());
                var staffId = requested ? option.FreeStaff[random.Next(option.FreeStaff.Count)] : SlotPlanner.PickStaff(option, load);
                var seats = menu.IsGroup && option.SeatsLeft >= 2 && random.Next(5) == 0 ? 2 : 1;

                count++;
                var cancelled = count % 11 == 0;
                var email = random.Next(3) != 0 ? $"guest{count}@example.com" : null;
                var source = preset.UseChannels
                    ? random.Next(20) switch
                    {
                        < 9 => ReservationSource.Web,
                        < 14 => ReservationSource.HotPepper,
                        < 16 => ReservationSource.Rakuten,
                        < 19 => ReservationSource.Phone,
                        _ => ReservationSource.WalkIn,
                    }
                    : random.Next(10) switch { < 7 => ReservationSource.Web, < 9 => ReservationSource.Phone, _ => ReservationSource.WalkIn };
                var externalId = source switch
                {
                    ReservationSource.HotPepper => $"BE{random.Next(10000000, 99999999)}",
                    ReservationSource.Rakuten => $"RB-{random.Next(100000, 999999)}",
                    _ => null,
                };
                var created = Min(option.Start, now).AddDays(-random.Next(1, 8)).AddHours(-random.Next(0, 8)).AddMinutes(-random.Next(0, 60));
                var r = new Reservation
                {
                    Code = $"S{count:000}-DEMO",
                    MenuId = menu.Id,
                    Menu = menu,
                    StaffId = staffId,
                    Staff = staffId is { } sid ? staffById[sid] : null,
                    StaffRequested = requested,
                    PartySize = seats,
                    Source = source,
                    ExternalId = externalId,
                    StartAt = option.Start,
                    EndAt = option.End,
                    CustomerName = SampleNames[random.Next(SampleNames.Length)],
                    Email = source == ReservationSource.Web ? email : null,
                    Phone = externalId is null || random.Next(2) == 0 ? $"090-0000-{random.Next(1000, 9999)}" : "",
                    Note = preset.SampleNotes[random.Next(preset.SampleNotes.Length)],
                    Status = cancelled ? ReservationStatus.Cancelled : ReservationStatus.Confirmed,
                    CreatedAt = created,
                    CancelledAt = cancelled ? Min(option.Start.AddDays(-1), now) : null,
                };

                // すでに過ぎた「前日」には、リマインドを送ったことにしておく
                if (!cancelled && r.Email is not null && DateOnly.FromDateTime(r.StartAt) <= today)
                {
                    r.ReminderSentAt = option.Start.Date.AddDays(-1).AddHours(18);
                }

                reservations.Add(r);
                if (!cancelled)
                {
                    booked.Add(new BookedItem(r.StartAt, r.EndAt, r.StaffId, r.MenuId, r.PartySize));
                }
            }
        }

        db.Reservations.AddRange(reservations);
        await db.SaveChangesAsync();

        // 送信箱にも、最近の予約確認メールとリマインドを入れておく（管理画面の「送信したメール」用）
        var baseUrl = publicBaseUrl.TrimEnd('/');
        foreach (var r in reservations.Where(r => r.Email is not null && r.CreatedAt > now.AddDays(-4)).OrderBy(r => r.CreatedAt))
        {
            var mail = MailTemplates.ForCustomer(MailKind.Confirmation, r, shop, $"{baseUrl}/Book/Manage?code={r.Code}");
            db.MailLogs.Add(new MailLog { ReservationId = r.Id, Kind = MailKind.Confirmation, To = r.Email!, Subject = mail.Subject, Body = mail.Body, CreatedAt = r.CreatedAt });
        }

        foreach (var r in reservations.Where(r => r.ReminderSentAt is { } t && t > now.AddDays(-3)))
        {
            var mail = MailTemplates.ForCustomer(MailKind.Reminder, r, shop, $"{baseUrl}/Book/Manage?code={r.Code}");
            db.MailLogs.Add(new MailLog { ReservationId = r.Id, Kind = MailKind.Reminder, To = r.Email!, Subject = mail.Subject, Body = mail.Body, CreatedAt = r.ReminderSentAt!.Value });
        }

        await db.SaveChangesAsync();

        if (preset.UseChannels)
        {
            await SeedChannelHistoryAsync(db, clock, shop, reservations, staff);
        }
    }

    /// <summary>
    /// 外部サイトとの連携の「これまで」を作る: 通知メールの取り込みの記録、要確認の1件、外部サイトで閉じる枠の一覧。
    /// </summary>
    private static async Task SeedChannelHistoryAsync(AppDbContext db, ShopClock clock, ShopSetting shop, List<Reservation> reservations, List<Staff> staff)
    {
        var now = clock.Now;

        // 1. 最近取り込んだ通知メール（デモ用の架空の書式）
        foreach (var r in reservations.Where(r => r.IsExternal && r.CreatedAt > now.AddDays(-5)).OrderBy(r => r.CreatedAt))
        {
            var sample = ChannelMailSamples.Build(r.Source, ExternalMailKind.New, r.ExternalId!, r.StartAt, r.Menu!.Name, r.Menu.Price * r.PartySize,
                r.CustomerName, r.StaffRequested ? r.Staff?.Name : null, shop.ShopName);
            db.ChannelImportLogs.Add(new ChannelImportLog
            {
                Source = r.Source, ReceivedAt = r.CreatedAt, Subject = sample.Subject, RawText = sample.Text, ExternalId = r.ExternalId,
                Result = ImportResult.Imported, ReservationId = r.Id, Resolved = true,
                Message = $"{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 {r.CustomerName} 様（{r.Menu.Name}{(r.Staff is null ? "" : "・" + r.Staff.Name)}）を取り込みました。",
            });
        }

        foreach (var r in reservations.Where(r => r.IsExternal && r.IsCancelled && r.CancelledAt > now.AddDays(-5)))
        {
            var sample = ChannelMailSamples.Build(r.Source, ExternalMailKind.Cancel, r.ExternalId!, r.StartAt, r.Menu!.Name, r.Menu.Price, r.CustomerName, null, shop.ShopName);
            db.ChannelImportLogs.Add(new ChannelImportLog
            {
                Source = r.Source, ReceivedAt = r.CancelledAt!.Value, Subject = sample.Subject, RawText = sample.Text, ExternalId = r.ExternalId,
                Result = ImportResult.Cancelled, ReservationId = r.Id, Resolved = true,
                Message = $"{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 {r.CustomerName} 様の予約をキャンセルにしました。",
            });
        }

        // 2. 要確認: 外部サイトで入った予約が、自社の予約と重なった（外部サイトの枠を閉じる前に入った想定）
        var clash = reservations.Where(r => !r.IsExternal && !r.IsCancelled && r.Staff is not null && r.StartAt > now.AddDays(1)).OrderBy(r => r.StartAt).FirstOrDefault();
        if (clash is not null)
        {
            var sample = ChannelMailSamples.Build(ReservationSource.HotPepper, ExternalMailKind.New, "BE90000123", clash.StartAt, clash.Menu!.Name, clash.Menu.Price,
                "大野 七海", clash.Staff!.Name, shop.ShopName);
            db.ChannelImportLogs.Add(new ChannelImportLog
            {
                Source = ReservationSource.HotPepper, ReceivedAt = now.AddHours(-2), Subject = sample.Subject, RawText = sample.Text, ExternalId = "BE90000123",
                Result = ImportResult.Conflict, Resolved = false,
                Message = $"要確認: 指名されたスタッフが、その時間は空いていません（お休み・ほかの予約）。外部サイトでは予約が確定しているので、お客さまへの連絡か、担当・時間の調整をしてください。（{clash.Menu.Name}）",
            });
        }

        // 3. 外部サイトで閉じる枠（ホットペッパーは手作業、楽天はデモで自動）
        foreach (var r in reservations.Where(r => !r.IsCancelled && r.StartAt > now && r.CreatedAt > now.AddDays(-3)).OrderBy(r => r.CreatedAt))
        {
            foreach (var channel in SlotSyncService.ExternalChannels.Where(c => c != r.Source))
            {
                var manual = channel == ReservationSource.HotPepper;
                var done = manual && r.CreatedAt < now.AddDays(-2); // おととい以前の分は済み、それより新しい分はまだ
                db.SlotSyncTasks.Add(new SlotSyncTask
                {
                    Channel = channel, Action = SyncAction.Close, ReservationId = r.Id, StartAt = r.StartAt, EndAt = r.EndAt,
                    StaffName = r.Staff?.Name, MenuName = r.Menu?.Name, CreatedAt = r.CreatedAt,
                    Status = manual ? (done ? SyncStatus.Done : SyncStatus.Pending) : SyncStatus.Simulated,
                    DoneAt = manual ? (done ? r.CreatedAt.AddHours(3) : null) : r.CreatedAt,
                });
            }
        }

        var hpb = await db.ChannelSettings.FirstAsync(c => c.Source == ReservationSource.HotPepper);
        hpb.LastImportedAt = reservations.Where(r => r.Source == ReservationSource.HotPepper).Select(r => (DateTime?)r.CreatedAt).Where(t => t < now).Max();
        var rakuten = await db.ChannelSettings.FirstAsync(c => c.Source == ReservationSource.Rakuten);
        rakuten.LastImportedAt = reservations.Where(r => r.Source == ReservationSource.Rakuten).Select(r => (DateTime?)r.CreatedAt).Where(t => t < now).Max();
        await db.SaveChangesAsync();
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
