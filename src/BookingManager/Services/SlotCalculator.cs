namespace BookingManager.Services;

/// <summary>ある日の営業状態。IsOpen が false なら定休日・臨時休業日。</summary>
public sealed record DaySchedule(bool IsOpen, TimeOnly Open, TimeOnly Close)
{
    public static DaySchedule Closed { get; } = new(false, TimeOnly.MinValue, TimeOnly.MinValue);
}

/// <summary>すでに埋まっている時間帯（開始を含み、終了を含まない）。</summary>
public readonly record struct TimeRange(DateTime Start, DateTime End)
{
    public bool Overlaps(TimeRange other) => Start < other.End && other.Start < End;
}

/// <summary>予約枠のルール。</summary>
/// <param name="IntervalMinutes">枠の刻み（30 なら 10:00, 10:30, ...）</param>
/// <param name="LeadMinutes">開始の何分前まで受け付けるか</param>
/// <param name="MaxDaysAhead">今日から何日先まで受け付けるか</param>
public sealed record SlotRules(int IntervalMinutes, int LeadMinutes, int MaxDaysAhead);

/// <summary>画面に並べる 1 枠。Available が false の枠は「×（予約済み）」として表示する。</summary>
public sealed record SlotInfo(DateTime Start, DateTime End, bool Available);

/// <summary>
/// 空き枠の計算。DB に触らない純粋なロジックなので、単体テストで細かく確かめられる。
/// </summary>
public static class SlotCalculator
{
    /// <summary>
    /// 指定日の枠を、営業時間の中で刻みごとに並べて返す。
    /// 受付の締め切りを過ぎた枠・受付期間外の日は含めない。予約と重なる枠は Available = false。
    /// </summary>
    public static IReadOnlyList<SlotInfo> GetSlots(
        DateOnly date,
        DaySchedule schedule,
        int durationMinutes,
        IEnumerable<TimeRange> booked,
        SlotRules rules,
        DateTime now)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(durationMinutes, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(rules.IntervalMinutes, 0);

        if (!schedule.IsOpen || !IsWithinBookingWindow(date, rules, now))
        {
            return [];
        }

        var openMinutes = ToMinutes(schedule.Open);
        var closeMinutes = ToMinutes(schedule.Close);
        var earliestStart = now.AddMinutes(rules.LeadMinutes);
        var bookedList = booked as IReadOnlyCollection<TimeRange> ?? booked.ToList();
        var dayStart = date.ToDateTime(TimeOnly.MinValue);

        var slots = new List<SlotInfo>();
        for (var m = openMinutes; m + durationMinutes <= closeMinutes; m += rules.IntervalMinutes)
        {
            var start = dayStart.AddMinutes(m);
            if (start < earliestStart)
            {
                continue;
            }

            var candidate = new TimeRange(start, start.AddMinutes(durationMinutes));
            var free = !bookedList.Any(candidate.Overlaps);
            slots.Add(new SlotInfo(candidate.Start, candidate.End, free));
        }

        return slots;
    }

    /// <summary>この開始時刻で予約できるか（枠の刻みに合っていて、空いていて、受付期間内か）。</summary>
    public static bool CanBook(
        DateTime start,
        DaySchedule schedule,
        int durationMinutes,
        IEnumerable<TimeRange> booked,
        SlotRules rules,
        DateTime now)
    {
        return GetSlots(DateOnly.FromDateTime(start), schedule, durationMinutes, booked, rules, now)
            .Any(s => s.Available && s.Start == start);
    }

    /// <summary>今日〜MaxDaysAhead 日後の範囲か。</summary>
    public static bool IsWithinBookingWindow(DateOnly date, SlotRules rules, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        return date >= today && date <= today.AddDays(rules.MaxDaysAhead);
    }

    private static int ToMinutes(TimeOnly t) => t.Hour * 60 + t.Minute;
}
