using System.Globalization;
using System.Text;
using BookingManager.Models;

namespace BookingManager.Services;

/// <summary>予約一覧を CSV にする。Excel でそのまま開けるよう UTF-8（BOM 付き）で出す。</summary>
public static class CsvExporter
{
    private static readonly string[] Header =
        ["予約番号", "日付", "開始", "終了", "メニュー", "料金", "担当", "指名", "人数", "お名前", "電話番号", "メール", "ご要望", "受け方", "状態", "受付日時"];

    public static byte[] ToBytes(IEnumerable<Reservation> reservations)
    {
        var text = Build(reservations);
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text)];
    }

    public static string Build(IEnumerable<Reservation> reservations)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        AppendRow(sb, Header);
        foreach (var r in reservations)
        {
            AppendRow(sb,
            [
                r.Code,
                r.StartAt.ToString("yyyy/MM/dd", ci),
                r.StartAt.ToString("HH:mm", ci),
                r.EndAt.ToString("HH:mm", ci),
                r.Menu?.Name ?? "",
                r.Menu is null ? "" : (r.Menu.Price * r.PartySize).ToString(ci),
                r.Staff?.Name ?? "",
                r.StaffRequested ? "指名" : "",
                r.PartySize.ToString(ci),
                r.CustomerName,
                r.Phone,
                r.Email ?? "",
                r.Note ?? "",
                MailTemplates.SourceName(r.Source),
                r.IsCancelled ? "キャンセル" : "予約中",
                r.CreatedAt.ToString("yyyy/MM/dd HH:mm", ci),
            ]);
        }

        return sb.ToString();
    }

    private static void AppendRow(StringBuilder sb, IReadOnlyList<string> values)
    {
        for (var i = 0; i < values.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Escape(values[i]));
        }

        sb.Append("\r\n");
    }

    /// <summary>
    /// カンマ・改行・ダブルクォートを含む値はクォートで囲む。
    /// 「=」などで始まる値は Excel で式として動かないよう、先頭に ' を付ける（CSV インジェクション対策）。
    /// </summary>
    public static string Escape(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
