using System.ComponentModel.DataAnnotations;

namespace BookingManager.Models;

/// <summary>講師・スタイリスト・施術者など、予約を担当する人。</summary>
public class Staff
{
    public int Id { get; set; }

    [Display(Name = "名前")]
    [Required(ErrorMessage = "{0}を入力してください")]
    [StringLength(30, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string Name { get; set; } = "";

    [Display(Name = "肩書き")]
    [StringLength(30, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string? Role { get; set; }

    [Display(Name = "紹介文")]
    [StringLength(300, ErrorMessage = "{0}は{1}文字以内で入力してください")]
    public string? Bio { get; set; }

    /// <summary>写真の代わりに出す丸いアイコンの色（#rrggbb）。</summary>
    [Display(Name = "アイコンの色")]
    [RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "{0}は #rrggbb の形で入力してください")]
    public string Color { get; set; } = "#5b8a72";

    /// <summary>出勤しない曜日のビット（日曜 = 1, 月曜 = 2, … 土曜 = 64）。</summary>
    public int OffDaysMask { get; set; }

    [Display(Name = "表示順")]
    public int SortOrder { get; set; }

    [Display(Name = "在籍中")]
    public bool IsActive { get; set; } = true;

    /// <summary>担当できるメニュー。</summary>
    public List<Menu> Menus { get; set; } = [];

    public bool IsOffOn(DayOfWeek day) => (OffDaysMask & (1 << (int)day)) != 0;

    public void SetOff(DayOfWeek day, bool off)
        => OffDaysMask = off ? OffDaysMask | (1 << (int)day) : OffDaysMask & ~(1 << (int)day);

    /// <summary>アイコンに出す 1 文字（名前の最初の文字）。</summary>
    public string Initial => string.IsNullOrEmpty(Name) ? "?" : char.IsSurrogate(Name[0]) ? Name[..2] : Name[..1];
}
