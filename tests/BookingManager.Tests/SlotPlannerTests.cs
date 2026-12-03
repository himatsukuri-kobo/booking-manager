using BookingManager.Services;

namespace BookingManager.Tests;

/// <summary>担当・定員を考えた空き枠の計算（DB なし）。</summary>
public class SlotPlannerTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 9, 0, 0);
    private static readonly DateOnly Wed = new(2026, 12, 9);
    private static readonly DaySchedule Open10To18 = new(true, new TimeOnly(10, 0), new TimeOnly(18, 0));
    private static readonly SlotRules Rules = new(30, 60, 30);
    private static DateTime At(int h, int m = 0) => Wed.ToDateTime(new TimeOnly(h, m));

    private static readonly MenuSpec Personal = new(1, 60, 1, [10, 20]);   // 担当 10・20 のマンツーマン
    private static readonly MenuSpec Class5 = new(2, 60, 5, [10, 20]);     // 定員 5 のクラス
    private static readonly int[] BothWorking = [10, 20];

    [Fact]
    public void 担当が2人なら_同じ時間に2件まで入る()
    {
        var booked = new List<BookedItem> { new(At(10), At(11), 10, 1) };
        var slot = SlotPlanner.Find(At(10), Open10To18, Personal, BothWorking, booked, Rules, Now)!;

        Assert.True(slot.Available);
        Assert.Equal([20], slot.FreeStaff);

        booked.Add(new(At(10), At(11), 20, 1));
        Assert.False(SlotPlanner.Find(At(10), Open10To18, Personal, BothWorking, booked, Rules, Now)!.Available);
    }

    [Fact]
    public void 指名した担当が埋まっていれば_ほかの人が空いていても予約できない()
    {
        BookedItem[] booked = [new(At(10), At(11), 10, 1)];

        Assert.False(SlotPlanner.Find(At(10), Open10To18, Personal, BothWorking, booked, Rules, Now, requestedStaffId: 10)!.Available);
        Assert.True(SlotPlanner.Find(At(10), Open10To18, Personal, BothWorking, booked, Rules, Now, requestedStaffId: 20)!.Available);
        Assert.True(SlotPlanner.Find(At(10), Open10To18, Personal, BothWorking, booked, Rules, Now)!.Available); // 指名なし
    }

    [Fact]
    public void 出勤していない担当には入らない()
    {
        var slots = SlotPlanner.GetOptions(Wed, Open10To18, Personal, [20], [], Rules, Now, requestedStaffId: 10);
        Assert.All(slots, s => Assert.False(s.Available));
    }

    [Fact]
    public void クラスは定員まで入り_残り席が減っていく()
    {
        var booked = new List<BookedItem> { new(At(10), At(11), 10, 2, Seats: 2), new(At(10), At(11), 10, 2) };
        var slot = SlotPlanner.Find(At(10), Open10To18, Class5, BothWorking, booked, Rules, Now)!;

        Assert.True(slot.Available);
        Assert.Equal(2, slot.SeatsLeft);
        Assert.Equal([10], slot.FreeStaff); // クラスの担当はそのまま

        booked.Add(new(At(10), At(11), 10, 2, Seats: 2));
        var full = SlotPlanner.Find(At(10), Open10To18, Class5, BothWorking, booked, Rules, Now)!;
        Assert.False(full.Available);
        Assert.Equal(0, full.SeatsLeft);
    }

    [Fact]
    public void クラスの担当が別のマンツーマンに入っている時間は_新しいクラスを開けない()
    {
        var spec = new MenuSpec(2, 60, 5, [10]);
        BookedItem[] booked = [new(At(10, 30), At(11, 30), 10, 1)];

        Assert.False(SlotPlanner.Find(At(10), Open10To18, spec, [10], booked, Rules, Now)!.Available);
        Assert.True(SlotPlanner.Find(At(11, 30), Open10To18, spec, [10], booked, Rules, Now)!.Available);
    }

    [Fact]
    public void 開始時刻を決めたメニューは_その時刻だけ並ぶ()
    {
        var spec = Class5 with { FixedStarts = [new TimeOnly(10, 30), new TimeOnly(17, 30), new TimeOnly(9, 0)] };
        var slots = SlotPlanner.GetOptions(Wed, Open10To18, spec, BothWorking, [], Rules, Now);

        // 9:00 は開店前、17:30 は閉店（18:00）を過ぎるので出ない
        Assert.Equal([At(10, 30)], slots.Select(s => s.Start));
        Assert.Equal(5, slots[0].SeatsLeft);
    }

    [Fact]
    public void 担当を決めないメニューは_お店全体で1件ずつ()
    {
        var shopMenu = new MenuSpec(3, 60, 1, []);
        BookedItem[] booked = [new(At(10), At(11), null, 3)];

        Assert.False(SlotPlanner.Find(At(10), Open10To18, shopMenu, [], booked, Rules, Now)!.Available);
        Assert.True(SlotPlanner.Find(At(11), Open10To18, shopMenu, [], booked, Rules, Now)!.Available);
    }

    [Fact]
    public void 指名なしでは_その日の担当件数が少ない人を選ぶ()
    {
        var option = new SlotOption(At(10), At(11), true, null, [10, 20]);

        Assert.Equal(10, SlotPlanner.PickStaff(option, new Dictionary<int, int>()));             // 同じなら表示順が先
        Assert.Equal(20, SlotPlanner.PickStaff(option, new Dictionary<int, int> { [10] = 3, [20] = 1 }));
    }
}
