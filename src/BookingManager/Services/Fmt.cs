using System.Globalization;

namespace BookingManager.Services;

/// <summary>画面に出す日付・時刻・金額の書き方をそろえる。</summary>
public static class Fmt
{
    private static readonly CultureInfo Ja = CultureInfo.GetCultureInfo("ja-JP");
    private static readonly string[] ShortDayNames = ["日", "月", "火", "水", "木", "金", "土"];

    public static string Day(DayOfWeek d) => ShortDayNames[(int)d];
    public static string DayName(DayOfWeek d) => ShortDayNames[(int)d] + "曜日";
    public static string Date(DateOnly d) => $"{d.Month}月{d.Day}日({Day(d.DayOfWeek)})";
    public static string Date(DateTime d) => Date(DateOnly.FromDateTime(d));
    public static string FullDate(DateTime d) => $"{d.Year}年{Date(d)}";
    public static string Time(DateTime d) => d.ToString("H:mm", Ja);
    public static string Time(TimeOnly t) => t.ToString("H:mm", Ja);
    public static string Range(DateTime start, DateTime end) => $"{Time(start)}〜{Time(end)}";
    public static string Yen(int price) => price == 0 ? "無料" : price.ToString("N0", Ja) + "円";
    public static string Iso(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
    public static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string DayClass(DayOfWeek d) => d switch { DayOfWeek.Sunday => "sun", DayOfWeek.Saturday => "sat", _ => "" };
}
