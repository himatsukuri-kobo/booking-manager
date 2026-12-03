using BookingManager.Services;

namespace BookingManager.Tests;

public class SlotCalculatorTests
{
    // 2026-12-08（火）9:00 を「今」とする
    private static readonly DateTime Now = new(2026, 12, 8, 9, 0, 0);
    private static readonly DateOnly Tomorrow = new(2026, 12, 9);
    private static readonly DaySchedule Open10To18 = new(true, new TimeOnly(10, 0), new TimeOnly(18, 0));
    private static readonly SlotRules Rules = new(IntervalMinutes: 30, LeadMinutes: 60, MaxDaysAhead: 30);

    private static DateTime At(DateOnly d, int h, int m = 0) => d.ToDateTime(new TimeOnly(h, m));

    [Fact]
    public void 営業時間の中で_刻みごとに枠が並ぶ()
    {
        var slots = SlotCalculator.GetSlots(Tomorrow, Open10To18, 60, [], Rules, Now);

        // 10:00〜17:00 開始の 30 分刻み（17:00 開始なら 18:00 に終わるので OK、17:30 開始は閉店を過ぎるので NG）
        Assert.Equal(15, slots.Count);
        Assert.Equal(At(Tomorrow, 10), slots[0].Start);
        Assert.Equal(At(Tomorrow, 17), slots[^1].Start);
        Assert.Equal(At(Tomorrow, 18), slots[^1].End);
        Assert.All(slots, s => Assert.True(s.Available));
    }

    [Fact]
    public void 所要時間が長いと_閉店に間に合わない枠は出ない()
    {
        var slots = SlotCalculator.GetSlots(Tomorrow, Open10To18, 90, [], Rules, Now);

        Assert.Equal(At(Tomorrow, 16, 30), slots[^1].Start);
        Assert.DoesNotContain(slots, s => s.End > At(Tomorrow, 18));
    }

    [Fact]
    public void 定休日_臨時休業日は枠がない()
    {
        Assert.Empty(SlotCalculator.GetSlots(Tomorrow, DaySchedule.Closed, 60, [], Rules, Now));
    }

    [Fact]
    public void 予約と重なる枠は満席になり_重ならない枠は空きのまま()
    {
        // 13:00〜14:00 に予約あり
        TimeRange[] booked = [new(At(Tomorrow, 13), At(Tomorrow, 14))];

        var slots = SlotCalculator.GetSlots(Tomorrow, Open10To18, 60, booked, Rules, Now)
            .ToDictionary(s => s.Start, s => s.Available);

        Assert.True(slots[At(Tomorrow, 12)]);        // 12:00〜13:00 はちょうど接するだけなので OK
        Assert.False(slots[At(Tomorrow, 12, 30)]);   // 12:30〜13:30 は重なる
        Assert.False(slots[At(Tomorrow, 13)]);
        Assert.False(slots[At(Tomorrow, 13, 30)]);
        Assert.True(slots[At(Tomorrow, 14)]);        // 14:00〜 は予約の終わりと接するだけ
    }

    [Fact]
    public void 受付の締め切りを過ぎた枠は出ない()
    {
        var today = DateOnly.FromDateTime(Now);
        var now = At(today, 12, 10); // 12:10。締め切り 60 分前なので 13:10 より前の枠は出ない

        var slots = SlotCalculator.GetSlots(today, Open10To18, 60, [], Rules, now);

        Assert.Equal(At(today, 13, 30), slots[0].Start);
    }

    [Theory]
    [InlineData(-1)]  // 昨日
    [InlineData(31)]  // 受付期間（30 日先まで）の外
    public void 受付期間の外の日は枠がない(int daysFromToday)
    {
        var date = DateOnly.FromDateTime(Now).AddDays(daysFromToday);
        Assert.Empty(SlotCalculator.GetSlots(date, Open10To18, 60, [], Rules, Now));
    }

    [Fact]
    public void 受付期間のちょうど最終日は予約できる()
    {
        var last = DateOnly.FromDateTime(Now).AddDays(30);
        Assert.NotEmpty(SlotCalculator.GetSlots(last, Open10To18, 60, [], Rules, Now));
    }

    [Fact]
    public void CanBook_は刻みに合わない時刻を受け付けない()
    {
        Assert.True(SlotCalculator.CanBook(At(Tomorrow, 10, 30), Open10To18, 60, [], Rules, Now));
        Assert.False(SlotCalculator.CanBook(At(Tomorrow, 10, 15), Open10To18, 60, [], Rules, Now));
        Assert.False(SlotCalculator.CanBook(At(Tomorrow, 9, 30), Open10To18, 60, [], Rules, Now));
    }

    [Fact]
    public void CanBook_は予約と重なる時刻を受け付けない()
    {
        TimeRange[] booked = [new(At(Tomorrow, 11), At(Tomorrow, 12, 30))];

        Assert.False(SlotCalculator.CanBook(At(Tomorrow, 10, 30), Open10To18, 60, booked, Rules, Now));
        Assert.False(SlotCalculator.CanBook(At(Tomorrow, 12), Open10To18, 30, booked, Rules, Now));
        Assert.True(SlotCalculator.CanBook(At(Tomorrow, 12, 30), Open10To18, 30, booked, Rules, Now));
        Assert.True(SlotCalculator.CanBook(At(Tomorrow, 10), Open10To18, 60, booked, Rules, Now));
    }

    [Fact]
    public void 刻みが15分なら枠も15分ごと()
    {
        var slots = SlotCalculator.GetSlots(Tomorrow, Open10To18, 30, [], Rules with { IntervalMinutes = 15 }, Now);

        Assert.Equal(At(Tomorrow, 10, 15), slots[1].Start);
        Assert.Equal(At(Tomorrow, 17, 30), slots[^1].Start);
    }
}
