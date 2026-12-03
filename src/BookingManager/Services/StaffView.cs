using BookingManager.Models;

namespace BookingManager.Services;

/// <summary>画面に出す担当の丸いアイコン（写真の代わりに、頭文字と色で見分ける）。</summary>
public static class StaffView
{
    public static string AvatarStyle(Staff s) => $"--avatar:{s.Color}";
}
