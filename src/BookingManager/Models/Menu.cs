using System.ComponentModel.DataAnnotations;

namespace BookingManager.Models;

/// <summary>予約できるメニュー（コース・レッスンなど）。</summary>
public class Menu
{
    public int Id { get; set; }

    [Display(Name = "メニュー名")]
    [Required(ErrorMessage = "{0}を入力してください")]
    [StringLength(50, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string Name { get; set; } = "";

    [Display(Name = "説明")]
    [StringLength(200, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string? Description { get; set; }

    [Display(Name = "所要時間（分）")]
    [Range(10, 480, ErrorMessage = "{0}は{1}〜{2}分で入力してください")]
    public int DurationMinutes { get; set; } = 60;

    [Display(Name = "料金（円）")]
    [Range(0, 1_000_000, ErrorMessage = "{0}は{1}〜{2}円で入力してください")]
    public int Price { get; set; }

    [Display(Name = "表示順")]
    public int SortOrder { get; set; }

    [Display(Name = "受付中")]
    public bool IsActive { get; set; } = true;

    /// <summary>1 枠に何人まで入れるか。1 ならマンツーマン（個別）、2 以上ならグループレッスン。</summary>
    [Display(Name = "定員（1枠の人数）")]
    [Range(1, 100, ErrorMessage = "{0}は{1}〜{2}人で入力してください")]
    public int Capacity { get; set; } = 1;

    /// <summary>お客さんが担当を選べるか（指名）。</summary>
    [Display(Name = "担当を選べる（指名）")]
    public bool AllowNomination { get; set; } = true;

    /// <summary>メニューの写真（wwwroot からのパス。なければ写真なしで表示）。</summary>
    [Display(Name = "写真のパス")]
    [StringLength(200)]
    public string? ImagePath { get; set; }

    /// <summary>
    /// 開始時刻を決めているメニュー（ヨガのクラスなど）は「10:00,19:30」のように書く。空なら営業時間の中で枠の刻みごとに受ける。
    /// </summary>
    [Display(Name = "開始時刻を固定（例: 10:00,19:30）")]
    [StringLength(200)]
    [RegularExpression(@"^\s*([0-2]?\d:[0-5]\d)(\s*,\s*[0-2]?\d:[0-5]\d)*\s*$", ErrorMessage = "「10:00,19:30」のように、時刻をカンマで区切って入力してください")]
    public string? FixedStartTimes { get; set; }

    /// <summary>このメニューを担当できる人。空なら担当を決めずに、お店全体で 1 件ずつ受ける。</summary>
    public List<Staff> Staff { get; set; } = [];

    public bool IsGroup => Capacity > 1;

    /// <summary>FixedStartTimes を時刻の一覧にする（書き方が正しくない部分は飛ばす）。</summary>
    public IReadOnlyList<TimeOnly> ParseFixedStartTimes()
        => string.IsNullOrWhiteSpace(FixedStartTimes)
            ? []
            : FixedStartTimes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => TimeOnly.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out var v) ? (TimeOnly?)v : null)
                .Where(t => t is not null).Select(t => t!.Value).Distinct().Order().ToList();
}
