using System.ComponentModel.DataAnnotations;

namespace BookingManager.Models;

/// <summary>お店の基本設定（1 行だけ持つ）。</summary>
public class ShopSetting
{
    public int Id { get; set; }

    [Display(Name = "お店・教室の名前")]
    [Required(ErrorMessage = "{0}を入力してください")]
    [StringLength(50)]
    public string ShopName { get; set; } = "";

    [Display(Name = "ひとこと紹介")]
    [StringLength(200)]
    public string? Tagline { get; set; }

    [Display(Name = "電話番号")]
    [StringLength(20)]
    public string? Phone { get; set; }

    [Display(Name = "住所")]
    [StringLength(100)]
    public string? Address { get; set; }

    [Display(Name = "予約枠の間隔（分）")]
    [Range(10, 120, ErrorMessage = "{0}は{1}〜{2}分で入力してください")]
    public int SlotIntervalMinutes { get; set; } = 30;

    [Display(Name = "受付の締め切り（開始の何分前まで）")]
    [Range(0, 7 * 24 * 60, ErrorMessage = "{0}は{1}〜{2}分で入力してください")]
    public int BookingLeadMinutes { get; set; } = 60;

    [Display(Name = "何日先まで予約を受けるか")]
    [Range(1, 180, ErrorMessage = "{0}は{1}〜{2}日で入力してください")]
    public int MaxDaysAhead { get; set; } = 30;

    [Display(Name = "お客さんが自分で変更・キャンセルできる期限（開始の何時間前まで）")]
    [Range(0, 14 * 24, ErrorMessage = "{0}は{1}〜{2}時間で入力してください")]
    public int ChangeDeadlineHours { get; set; } = 24;

    [Display(Name = "お店の紹介文")]
    [StringLength(600)]
    public string? Description { get; set; }

    [Display(Name = "アクセス（最寄り駅など）")]
    [StringLength(200)]
    public string? Access { get; set; }

    [Display(Name = "新しい予約の通知先メール")]
    [EmailAddress(ErrorMessage = "メールアドレスの形が正しくありません")]
    [StringLength(100)]
    public string? NotifyEmail { get; set; }

    /// <summary>担当の呼び方（講師・スタイリスト・施術者など）。</summary>
    [Display(Name = "担当の呼び方")]
    [StringLength(10)]
    public string StaffLabel { get; set; } = "スタッフ";

    /// <summary>見た目のテーマ（yoga / salon / seitai）。業種プリセットから入る。</summary>
    [StringLength(20)]
    public string Theme { get; set; } = "yoga";
}
