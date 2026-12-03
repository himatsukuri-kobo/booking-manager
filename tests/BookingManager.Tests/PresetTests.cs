using BookingManager.Data;
using BookingManager.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingManager.Tests;

/// <summary>業種プリセット（ヨガ・美容室・整体）のサンプルデータ。</summary>
public class PresetTests
{
    public static TheoryData<string> Keys => new(ShopPresets.All.Select(p => p.Key));

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task プリセットを入れると_お店_担当_メニュー_予約がそろう(string key)
    {
        using var testDb = new TestDb(seed: false);
        await using var db = testDb.CreateContext();
        var preset = ShopPresets.Get(key);

        await SeedData.ApplyPresetAsync(db, preset, testDb.Clock, "https://demo.example.com");

        var shop = await db.ShopSettings.SingleAsync();
        Assert.Equal(preset.Shop.ShopName, shop.ShopName);
        Assert.Contains("サンプル", shop.ShopName);
        Assert.Equal(key, shop.Theme);
        Assert.Equal(7, await db.BusinessHours.CountAsync());
        Assert.Equal(preset.Staff.Length, await db.Staff.CountAsync());
        Assert.Equal(preset.Menus.Length, await db.Menus.CountAsync());
        Assert.All(await db.Menus.Include(m => m.Staff).ToListAsync(), m => Assert.NotEmpty(m.Staff)); // どのメニューにも担当がいる
        Assert.True(await db.Reservations.CountAsync() > 30);
        Assert.True(await db.MailLogs.AnyAsync());
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public async Task サンプルの予約は_担当の重なりも定員オーバーもない(string key)
    {
        using var testDb = new TestDb(seed: false);
        await using var db = testDb.CreateContext();
        await SeedData.ApplyPresetAsync(db, ShopPresets.Get(key), testDb.Clock, "https://demo.example.com");

        var list = await db.Reservations.Include(r => r.Menu).Where(r => r.Status == ReservationStatus.Confirmed).ToListAsync();
        foreach (var group in list.GroupBy(r => r.StaffId))
        {
            var items = group.OrderBy(r => r.StartAt).ToList();
            for (var i = 0; i < items.Count; i++)
            for (var j = i + 1; j < items.Count && items[j].StartAt < items[i].EndAt; j++)
            {
                // 重なってよいのは、同じクラス（同じメニュー・同じ開始時刻）だけ
                Assert.True(items[i].MenuId == items[j].MenuId && items[i].StartAt == items[j].StartAt,
                    $"{items[i].Code} と {items[j].Code} が同じ担当で重なっています");
            }
        }

        foreach (var cls in list.Where(r => r.Menu!.IsGroup).GroupBy(r => (r.MenuId, r.StartAt)))
        {
            Assert.True(cls.Sum(r => r.PartySize) <= cls.First().Menu!.Capacity);
        }
    }

    [Fact]
    public void ないプリセット名はエラーにする()
    {
        Assert.False(ShopPresets.Exists("cafe"));
        Assert.Throws<ArgumentException>(() => ShopPresets.Get("cafe"));
    }
}
