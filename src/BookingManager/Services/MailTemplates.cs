using System.Text;
using BookingManager.Models;

namespace BookingManager.Services;

public sealed record MailContent(string Subject, string Body);

/// <summary>お客さん・お店に送るメールの文面。DB に触らない純粋な関数なので、テストで中身を確かめられる。</summary>
public static class MailTemplates
{
    public const string DemoFooter = "※ このメールは予約管理ツールのデモで作られたものです（実際には送られていません）。";

    /// <param name="manageUrl">「予約の確認・変更」ページの URL（予約番号入り）</param>
    public static MailContent ForCustomer(MailKind kind, Reservation r, ShopSetting shop, string manageUrl, DateTime? oldStart = null, bool demo = true)
    {
        var subject = kind switch
        {
            MailKind.Confirmation => $"【{shop.ShopName}】ご予約を承りました（{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜）",
            MailKind.Changed => $"【{shop.ShopName}】ご予約の日時を変更しました（{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜）",
            MailKind.Cancelled => $"【{shop.ShopName}】ご予約のキャンセルを承りました",
            MailKind.Reminder => $"【{shop.ShopName}】明日のご予約のお知らせ（{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜）",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        var b = new StringBuilder();
        b.AppendLine($"{r.CustomerName} 様").AppendLine();
        b.AppendLine(kind switch
        {
            MailKind.Confirmation => $"{shop.ShopName}です。ご予約ありがとうございます。\n次の内容で承りました。",
            MailKind.Changed => $"{shop.ShopName}です。ご予約の日時を、次のとおり変更しました。",
            MailKind.Cancelled => $"{shop.ShopName}です。次のご予約のキャンセルを承りました。\nまたのご利用をお待ちしております。",
            MailKind.Reminder => $"{shop.ShopName}です。明日のご予約のお知らせです。\nお気をつけてお越しください。",
            _ => "",
        });
        b.AppendLine();

        AppendDetails(b, r, shop, oldStart);

        if (kind != MailKind.Cancelled)
        {
            b.AppendLine();
            b.AppendLine("■ ご予約の確認・変更・キャンセル");
            b.AppendLine(manageUrl);
            b.AppendLine($"（予約番号と、ご予約のときの電話番号で確認できます。{DeadlineText(shop)}）");
        }

        AppendShopFooter(b, shop, demo);
        return new MailContent(subject, b.ToString());
    }

    /// <summary>お店あての「新しい予約が入りました」（キャンセル・変更のときも使う）。</summary>
    public static MailContent ForShop(Reservation r, ShopSetting shop, string adminUrl, string what = "新しい予約が入りました", bool demo = true)
    {
        var subject = $"【予約管理】{what}：{Fmt.Date(r.StartAt)} {Fmt.Time(r.StartAt)}〜 {r.CustomerName} 様";
        var b = new StringBuilder();
        b.AppendLine($"{what}。").AppendLine();
        AppendDetails(b, r, shop, null);
        b.AppendLine($"お名前　　：{r.CustomerName} 様");
        b.AppendLine($"電話番号　：{r.Phone}");
        if (!string.IsNullOrEmpty(r.Email)) b.AppendLine($"メール　　：{r.Email}");
        if (!string.IsNullOrEmpty(r.Note)) b.AppendLine($"ご要望　　：{r.Note}");
        b.AppendLine($"受け方　　：{SourceName(r.Source)}");
        b.AppendLine();
        b.AppendLine("■ 管理画面");
        b.AppendLine(adminUrl);
        if (demo)
        {
            b.AppendLine().AppendLine(DemoFooter);
        }

        return new MailContent(subject, b.ToString());
    }

    public static string KindName(MailKind kind) => kind switch
    {
        MailKind.Confirmation => "予約確認",
        MailKind.Changed => "日時の変更",
        MailKind.Cancelled => "キャンセル",
        MailKind.Reminder => "前日のリマインド",
        MailKind.ShopNotice => "お店への通知",
        _ => kind.ToString(),
    };

    public static string SourceName(ReservationSource s) => s switch
    {
        ReservationSource.Phone => "電話",
        ReservationSource.WalkIn => "店頭",
        ReservationSource.HotPepper => "ホットペッパー",
        ReservationSource.Rakuten => "楽天ビューティ",
        _ => "Web",
    };

    public static string DeadlineText(ShopSetting shop) => shop.ChangeDeadlineHours switch
    {
        0 => "開始の時刻まで、ご自身で変更・キャンセルできます",
        24 => "前日の同じ時刻まで、ご自身で変更・キャンセルできます",
        var h when h % 24 == 0 => $"{h / 24}日前の同じ時刻まで、ご自身で変更・キャンセルできます",
        var h => $"開始の{h}時間前まで、ご自身で変更・キャンセルできます",
    };

    private static void AppendDetails(StringBuilder b, Reservation r, ShopSetting shop, DateTime? oldStart)
    {
        b.AppendLine("━━━━━━━━━━━━━━━━━━━━");
        b.AppendLine($"予約番号　：{r.Code}");
        if (oldStart is { } old)
        {
            b.AppendLine($"変更前　　：{Fmt.FullDate(old)} {Fmt.Time(old)}〜");
        }

        b.AppendLine($"日時　　　：{Fmt.FullDate(r.StartAt)} {Fmt.Range(r.StartAt, r.EndAt)}");
        b.AppendLine($"メニュー　：{r.Menu?.Name}");
        if (r.Staff is not null)
        {
            b.AppendLine($"{Pad(shop.StaffLabel)}：{r.Staff.Name}{(r.StaffRequested ? "（ご指名）" : "")}");
        }

        if (r.PartySize > 1)
        {
            b.AppendLine($"人数　　　：{r.PartySize}名");
        }

        if (r.Menu is not null)
        {
            b.AppendLine($"料金　　　：{Fmt.Yen(r.Menu.Price * r.PartySize)}（当日お支払い）");
        }

        b.AppendLine("━━━━━━━━━━━━━━━━━━━━");
    }

    private static void AppendShopFooter(StringBuilder b, ShopSetting shop, bool demo)
    {
        b.AppendLine();
        b.AppendLine("――――――――――");
        b.AppendLine(shop.ShopName);
        if (!string.IsNullOrEmpty(shop.Address)) b.AppendLine(shop.Address);
        if (!string.IsNullOrEmpty(shop.Phone)) b.AppendLine($"TEL {shop.Phone}");
        if (demo)
        {
            b.AppendLine().AppendLine(DemoFooter);
        }
    }

    /// <summary>「担当」「講師」などの呼び方を、ほかの項目名（全角5文字）とそろえる。</summary>
    private static string Pad(string label) => label.Length >= 5 ? label : label + new string('　', 5 - label.Length);
}
