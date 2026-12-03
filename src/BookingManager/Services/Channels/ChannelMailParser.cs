using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using BookingManager.Models;

namespace BookingManager.Services.Channels;

public enum ExternalMailKind
{
    New,
    Cancel,
    Change,
}

/// <summary>通知メールから読み取った予約。</summary>
public sealed record ParsedExternalBooking(
    ExternalMailKind Kind,
    ReservationSource? Source,
    string? ExternalId,
    DateTime? Start,
    int? DurationMinutes,
    string? MenuName,
    string? StaffName,
    string? CustomerName,
    string? Phone,
    int? Price,
    string? Note)
{
    /// <summary>取り込みに足りない項目（空なら取り込める）。</summary>
    public IReadOnlyList<string> Missing
    {
        get
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(ExternalId)) list.Add("予約番号");
            if (Kind != ExternalMailKind.Cancel && Start is null) list.Add("来店日時");
            if (Kind == ExternalMailKind.New && string.IsNullOrEmpty(CustomerName)) list.Add("お客様名");
            return list;
        }
    }
}

/// <summary>
/// ホットペッパービューティー・楽天ビューティの「予約が入りました」「キャンセルされました」などの通知メールを読み取る。
///
/// 実際の通知メールの書式は公開されていないため、書式そのものには頼らず、
/// 「予約番号」「来店日時」「メニュー」「スタッフ」などの **項目名** を手がかりに読む。
/// 【予約番号】BE12345678 ／ 予約番号：BE12345678 ／ ■予約番号 BE12345678 のような書き方はどれも読める。
/// 本番で使う前に、お店に届いた本物のメールを「取り込みテスト」に貼って、読み取れるか確かめること。
/// </summary>
public static partial class ChannelMailParser
{
    private static readonly (string Field, string[] Labels)[] Fields =
    [
        ("id", ["予約番号", "予約ID", "予約No", "予約NO", "受付番号"]),
        ("start", ["来店日時", "ご来店日時", "来店予定日時", "予約日時", "ご予約日時", "日時"]),
        ("newstart", ["変更後の来店日時", "変更後日時", "変更後"]),
        ("menu", ["メニュー", "クーポン", "コース", "施術内容"]),
        ("staff", ["スタッフ", "担当スタッフ", "指名スタッフ", "担当者", "担当", "スタイリスト", "施術者"]),
        ("name", ["お客様名", "お客さま名", "予約者名", "氏名", "お名前"]),
        ("phone", ["電話番号", "TEL", "連絡先"]),
        ("price", ["合計金額", "お支払い予定金額", "金額", "料金"]),
        ("duration", ["所要時間", "施術時間"]),
        ("note", ["ご要望", "要望", "備考", "お客様からのメッセージ", "メッセージ"]),
    ];

    public static ParsedExternalBooking Parse(string text, DateTime receivedAt, ReservationSource? hint = null)
    {
        var normalized = (text ?? "").Normalize(NormalizationForm.FormKC).Replace("\r\n", "\n");
        var values = ReadFields(normalized);

        var kind = DetectKind(normalized);
        var startText = kind == ExternalMailKind.Change && values.TryGetValue("newstart", out var ns) ? ns : values.GetValueOrDefault("start");
        var start = ParseDateTime(startText, receivedAt);
        var duration = ParseMinutes(values.GetValueOrDefault("duration")) ?? ParseMinutes(values.GetValueOrDefault("menu"));

        return new ParsedExternalBooking(
            kind,
            DetectSource(normalized) ?? hint,
            CleanId(values.GetValueOrDefault("id")),
            start,
            duration,
            Clean(values.GetValueOrDefault("menu")),
            CleanStaff(values.GetValueOrDefault("staff")),
            CleanName(values.GetValueOrDefault("name")),
            Clean(values.GetValueOrDefault("phone")),
            ParseYen(values.GetValueOrDefault("price")),
            Clean(values.GetValueOrDefault("note")));
    }

    public static ReservationSource? DetectSource(string text)
    {
        if (text.Contains("ホットペッパー") || text.Contains("HOT PEPPER", StringComparison.OrdinalIgnoreCase) || text.Contains("SALON BOARD", StringComparison.OrdinalIgnoreCase))
            return ReservationSource.HotPepper;
        if (text.Contains("楽天ビューティ") || text.Contains("Rakuten Beauty", StringComparison.OrdinalIgnoreCase))
            return ReservationSource.Rakuten;
        return null;
    }

    private static ExternalMailKind DetectKind(string text)
    {
        // 件名・本文の最初のほうで判断する（本文の下の「キャンセルポリシー」などに引っぱられないように）
        var head = string.Join("\n", text.Split('\n').Take(8));
        if (head.Contains("キャンセル")) return ExternalMailKind.Cancel;
        if (head.Contains("変更")) return ExternalMailKind.Change;
        return ExternalMailKind.New;
    }

    private static Dictionary<string, string> ReadFields(string text)
    {
        var result = new Dictionary<string, string>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            foreach (var (field, labels) in Fields)
            {
                if (result.ContainsKey(field)) continue;
                foreach (var label in labels)
                {
                    var m = Regex.Match(line, @"^[【\[■●◆・\-\*]*\s*" + Regex.Escape(label) + @"\s*[】\]]?\s*[:：]?\s*(?<v>.+)$");
                    if (m.Success && m.Groups["v"].Value.Trim().Length > 0)
                    {
                        result[field] = m.Groups["v"].Value.Trim();
                        goto nextLine;
                    }
                }
            }
            nextLine:;
        }

        return result;
    }

    /// <summary>「2026年12月5日(土) 14:00」「2026/12/05 14:00」「12月5日（土）14:00〜」などを読む。年がなければ受信日から近い未来の日にする。</summary>
    public static DateTime? ParseDateTime(string? text, DateTime receivedAt)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = DateWithYear().Match(text);
        int year, month, day;
        if (m.Success)
        {
            year = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
            month = int.Parse(m.Groups["mo"].Value, CultureInfo.InvariantCulture);
            day = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
        }
        else
        {
            m = DateWithoutYear().Match(text);
            if (!m.Success) return null;
            month = int.Parse(m.Groups["mo"].Value, CultureInfo.InvariantCulture);
            day = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            year = receivedAt.Year;
            if (new DateTime(year, Math.Clamp(month, 1, 12), 1) < new DateTime(receivedAt.Year, receivedAt.Month, 1).AddMonths(-1)) year++;
        }

        var t = TimeOfDay().Match(text, m.Index + m.Length);
        if (!t.Success) return null;
        try
        {
            return new DateTime(year, month, day, int.Parse(t.Groups["h"].Value, CultureInfo.InvariantCulture), int.Parse(t.Groups["mi"].Value, CultureInfo.InvariantCulture), 0);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static int? ParseMinutes(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var m = Minutes().Match(text);
        return m.Success ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
    }

    private static int? ParseYen(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var m = Yen().Match(text.Replace(",", ""));
        return m.Success ? int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) : null;
    }

    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    private static string? CleanId(string? v) => Clean(v)?.Split(' ', '　', '(', '（')[0];

    private static string? CleanName(string? v)
    {
        var s = Clean(v);
        if (s is null) return null;
        s = Regex.Replace(s, @"\s*[\(（].*?[\)）]\s*", " ").Trim(); // （ヤマダ ハナコ）などの読みがなを外す
        return Regex.Replace(s, @"\s*様$", "").Trim();
    }

    private static string? CleanStaff(string? v)
    {
        var s = Clean(v);
        if (s is null || s.Contains("指名なし") || s.Contains("なし") || s == "-") return null;
        return Regex.Replace(s, @"\s*[\(（].*?[\)）]\s*", "").Trim();
    }

    [GeneratedRegex(@"(?<y>20\d{2})\s*[年/\-.]\s*(?<mo>\d{1,2})\s*[月/\-.]\s*(?<d>\d{1,2})\s*日?")]
    private static partial Regex DateWithYear();

    [GeneratedRegex(@"(?<mo>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*日")]
    private static partial Regex DateWithoutYear();

    [GeneratedRegex(@"(?<h>\d{1,2})\s*[:：時]\s*(?<mi>\d{2})")]
    private static partial Regex TimeOfDay();

    [GeneratedRegex(@"(?<n>\d{2,3})\s*分")]
    private static partial Regex Minutes();

    [GeneratedRegex(@"(?<n>\d{3,7})\s*円")]
    private static partial Regex Yen();
}
