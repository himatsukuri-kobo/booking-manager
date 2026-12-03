namespace BookingManager.Services;

/// <summary>すでに入っている予約 1 件（空き枠の計算に使う分だけ）。</summary>
/// <param name="StaffId">担当。担当を決めないメニューなら null（お店全体で 1 件ずつ）</param>
/// <param name="Seats">使っている席の数（グループレッスンの人数）</param>
public sealed record BookedItem(DateTime Start, DateTime End, int? StaffId, int MenuId, int Seats = 1)
{
    public TimeRange Range => new(Start, End);
}

/// <summary>空き枠を計算するときのメニューの情報。</summary>
/// <param name="StaffIds">担当できる人（表示順）。空なら担当を決めないメニュー</param>
/// <param name="FixedStarts">開始時刻を決めているメニュー（クラスなど）の開始時刻。null か空なら枠の刻みごと</param>
public sealed record MenuSpec(int MenuId, int DurationMinutes, int Capacity, IReadOnlyList<int> StaffIds, IReadOnlyList<TimeOnly>? FixedStarts = null)
{
    public bool HasFixedStarts => FixedStarts is { Count: > 0 };

    public bool IsGroup => Capacity > 1;
    public bool UsesStaff => StaffIds.Count > 0;
}

/// <summary>
/// 画面に並べる 1 枠。
/// FreeStaff は、この枠を担当できる人（担当を決めないメニューなら null が 1 つ）。
/// SeatsLeft はグループレッスンの残り席（個別メニューなら null）。
/// </summary>
public sealed record SlotOption(DateTime Start, DateTime End, bool Available, int? SeatsLeft, IReadOnlyList<int?> FreeStaff);

/// <summary>
/// 担当・定員を考えた空き枠の計算。DB に触らない純粋なロジック。
///
/// ・個別メニュー（定員 1）: その時間に、担当できる人のうち 1 人でも手が空いていれば予約できる
/// ・グループレッスン（定員 2 以上）: 同じメニュー・同じ開始時刻の予約は「同じクラス」とみなし、定員まで入れる。
///   まだ誰も入っていない時間は、担当できる人が空いていれば新しいクラスを開ける
/// ・担当を決めないメニュー: お店全体を 1 人の担当とみなす（以前の「同じ時間に 1 件まで」と同じ動き）
/// </summary>
public static class SlotPlanner
{
    /// <param name="workingStaffIds">その日に出勤している人</param>
    /// <param name="requestedStaffId">指名された人（null なら指名なし）</param>
    public static IReadOnlyList<SlotOption> GetOptions(
        DateOnly date,
        DaySchedule schedule,
        MenuSpec menu,
        IReadOnlyCollection<int> workingStaffIds,
        IEnumerable<BookedItem> booked,
        SlotRules rules,
        DateTime now,
        int? requestedStaffId = null)
    {
        var bookedList = booked as IReadOnlyCollection<BookedItem> ?? booked.ToList();
        var resources = Resources(menu, workingStaffIds, requestedStaffId);

        // 枠の候補（営業時間・受付の締め切り・受付期間）は SlotCalculator に任せる
        var candidates = menu.HasFixedStarts
            ? FixedCandidates(date, schedule, menu, rules, now)
            : SlotCalculator.GetSlots(date, schedule, menu.DurationMinutes, [], rules, now);
        var result = new List<SlotOption>(candidates.Count);
        foreach (var c in candidates)
        {
            result.Add(Evaluate(c.Start, c.End, menu, resources, bookedList, requestedStaffId));
        }

        return result;
    }

    /// <summary>この開始時刻の枠を返す（刻みに合わない・受付外なら null）。</summary>
    public static SlotOption? Find(
        DateTime start,
        DaySchedule schedule,
        MenuSpec menu,
        IReadOnlyCollection<int> workingStaffIds,
        IEnumerable<BookedItem> booked,
        SlotRules rules,
        DateTime now,
        int? requestedStaffId = null)
        => GetOptions(DateOnly.FromDateTime(start), schedule, menu, workingStaffIds, booked, rules, now, requestedStaffId)
            .FirstOrDefault(o => o.Start == start);

    /// <summary>
    /// 指名なしのとき、空いている人の中から担当を選ぶ。
    /// その日の担当件数がいちばん少ない人を選び、同じなら表示順が先の人にする（特定の人に偏らないように）。
    /// </summary>
    public static int? PickStaff(SlotOption option, IReadOnlyDictionary<int, int> loadByStaff)
        => option.FreeStaff
            .Select((id, order) => (id, order))
            .OrderBy(x => x.id is { } i ? loadByStaff.GetValueOrDefault(i) : 0)
            .ThenBy(x => x.order)
            .Select(x => x.id)
            .FirstOrDefault();

    /// <summary>開始時刻を決めているメニューの候補（営業時間に収まり、受付の締め切り前のものだけ）。</summary>
    private static IReadOnlyList<SlotInfo> FixedCandidates(DateOnly date, DaySchedule schedule, MenuSpec menu, SlotRules rules, DateTime now)
    {
        if (!schedule.IsOpen || !SlotCalculator.IsWithinBookingWindow(date, rules, now)) return [];

        var earliest = now.AddMinutes(rules.LeadMinutes);
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var close = date.ToDateTime(schedule.Close);
        return menu.FixedStarts!
            .Where(t => t >= schedule.Open)
            .Select(t => dayStart.Add(t.ToTimeSpan()))
            .Where(start => start >= earliest && start.AddMinutes(menu.DurationMinutes) <= close)
            .Select(start => new SlotInfo(start, start.AddMinutes(menu.DurationMinutes), true))
            .ToList();
    }

    private static IReadOnlyList<int?> Resources(MenuSpec menu, IReadOnlyCollection<int> working, int? requested)
    {
        if (!menu.UsesStaff)
        {
            return [null];
        }

        var list = menu.StaffIds.Where(working.Contains).Select(id => (int?)id);
        if (requested is { } r)
        {
            list = list.Where(id => id == r);
        }

        return list.ToList();
    }

    private static SlotOption Evaluate(
        DateTime start, DateTime end, MenuSpec menu, IReadOnlyList<int?> resources,
        IReadOnlyCollection<BookedItem> booked, int? requested)
    {
        var range = new TimeRange(start, end);

        if (menu.IsGroup)
        {
            var sameClass = booked.Where(b => b.MenuId == menu.MenuId && b.Start == start).ToList();
            if (sameClass.Count > 0)
            {
                // すでに開いているクラスに入る。担当はそのクラスの担当
                var classStaff = sameClass[0].StaffId;
                var seatsLeft = Math.Max(0, menu.Capacity - sameClass.Sum(b => b.Seats));
                var staffOk = requested is null || requested == classStaff;
                return new SlotOption(start, end, seatsLeft > 0 && staffOk, staffOk ? seatsLeft : 0, staffOk ? [classStaff] : []);
            }
        }

        var free = resources.Where(r => !booked.Any(b => b.StaffId == r && b.Range.Overlaps(range))).ToList();
        return new SlotOption(start, end, free.Count > 0, menu.IsGroup ? (free.Count > 0 ? menu.Capacity : 0) : null, free);
    }
}
