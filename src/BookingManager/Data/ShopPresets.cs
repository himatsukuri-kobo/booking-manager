using BookingManager.Models;

namespace BookingManager.Data;

/// <summary>業種プリセットのスタッフ（Menus はメニューの Key で指定）。</summary>
public sealed record PresetStaff(string Name, string Role, string Bio, string Color, DayOfWeek[] OffDays, string[] MenuKeys);

/// <summary>業種プリセットのメニュー。</summary>
public sealed record PresetMenu(
    string Key, string Name, string Description, int DurationMinutes, int Price,
    int Capacity = 1, bool AllowNomination = true, string? FixedStartTimes = null, string? Image = null);

/// <summary>
/// 業種プリセット。初回起動時のサンプルデータ（お店の情報・営業時間・担当・メニュー・予約）と、見た目のテーマを決める。
/// 設定 Shop:Preset（yoga / salon / seitai）で切り替える。お店の名前・住所・電話番号・お客さんはすべて架空。
/// </summary>
public sealed class ShopPreset
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required ShopSetting Shop { get; init; }
    public required (DayOfWeek Day, TimeOnly? Open, TimeOnly? Close)[] Hours { get; init; }
    public required PresetStaff[] Staff { get; init; }
    public required PresetMenu[] Menus { get; init; }
    public required string?[] SampleNotes { get; init; }

    /// <summary>ホットペッパービューティー・楽天ビューティとつないだ状態にするか（美容室・整体院）。</summary>
    public bool UseChannels { get; init; }

    /// <summary>1 日に入れるサンプル予約の数（最小・最大）。</summary>
    public (int Min, int Max) ReservationsPerDay { get; init; } = (3, 7);
}

public static class ShopPresets
{
    public const string DefaultKey = "yoga";

    public static IReadOnlyList<ShopPreset> All { get; } = [Yoga(), Salon(), Seitai()];

    public static ShopPreset Get(string? key)
        => All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))
           ?? throw new ArgumentException($"業種プリセット「{key}」はありません。{string.Join(" / ", All.Select(p => p.Key))} から選んでください。", nameof(key));

    public static bool Exists(string? key) => All.Any(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    private static TimeOnly T(int h, int m = 0) => new(h, m);

    private static (DayOfWeek, TimeOnly?, TimeOnly?)[] Week(
        DayOfWeek[] closed, (TimeOnly Open, TimeOnly Close) weekday, (TimeOnly Open, TimeOnly Close) saturday, (TimeOnly Open, TimeOnly Close) sunday)
        => Enum.GetValues<DayOfWeek>().Select(d =>
        {
            if (closed.Contains(d)) return (d, (TimeOnly?)null, (TimeOnly?)null);
            var (open, close) = d switch
            {
                DayOfWeek.Saturday => saturday,
                DayOfWeek.Sunday => sunday,
                _ => weekday,
            };
            return (d, (TimeOnly?)open, (TimeOnly?)close);
        }).ToArray();

    private static ShopPreset Yoga() => new()
    {
        Key = "yoga",
        Label = "ヨガ教室",
        Shop = new ShopSetting
        {
            ShopName = "こもれびヨガ教室（サンプル）",
            Tagline = "少人数でゆったり。はじめての方も、お仕事帰りの方も。",
            Description = "駅から歩いて5分、木の床とやわらかい光の小さなスタジオです。定員8名までの少人数クラスと、マンツーマンのパーソナルレッスンがあります。マット・ウェアの貸し出しもあるので、お仕事帰りに手ぶらでどうぞ。",
            Access = "〇〇線「〇〇駅」東口から徒歩5分（架空）",
            Phone = "03-0000-0000",
            Address = "東京都〇〇区〇〇 1-2-3 こもれびビル2階（架空の住所）",
            NotifyEmail = "studio@example.com",
            StaffLabel = "講師",
            Theme = "yoga",
            SlotIntervalMinutes = 30,
            BookingLeadMinutes = 60,
            MaxDaysAhead = 30,
            ChangeDeadlineHours = 24,
        },
        Hours = Week([DayOfWeek.Monday], (T(10), T(21)), (T(9), T(17)), (T(9), T(15))),
        Staff =
        [
            new("森川 あおい", "主任講師", "ヨガ歴15年。体がかたい方・はじめての方のクラスが得意です。呼吸を大切にした、ゆっくりのレッスンをしています。", "#5b8a72", [DayOfWeek.Monday], ["trial", "morning", "night", "personal", "stretch"]),
            new("早瀬 ゆう", "講師", "元ダンサー。肩こり・姿勢の改善を目指すパーソナルレッスンが人気です。", "#c58b5b", [DayOfWeek.Monday, DayOfWeek.Wednesday], ["trial", "night", "personal", "stretch"]),
            new("春日 みなみ", "講師", "マタニティ・産後ヨガの資格あり。週末の朝のクラスを担当しています。", "#8a7bb0", [DayOfWeek.Monday, DayOfWeek.Thursday], ["trial", "morning", "stretch"]),
        ],
        Menus =
        [
            new("trial", "はじめての体験ヨガ", "初めての方向けの少人数クラス。呼吸と基本のポーズを、ひとつずつ練習します。マット・ウェアの貸し出し無料。", 60, 1000, Capacity: 6, AllowNomination: false, FixedStartTimes: "10:30,13:00,19:00", Image: "menu-trial.jpg"),
            new("morning", "朝のリフレッシュヨガ", "1日の始まりに、体をゆっくり目覚めさせるクラスです。", 60, 2200, Capacity: 8, AllowNomination: false, FixedStartTimes: "9:00,10:30", Image: "menu-morning.jpg"),
            new("night", "夜のやさしいヨガ", "お仕事帰りに。ゆるめのポーズと瞑想で、よく眠れる体に。", 60, 2200, Capacity: 8, AllowNomination: false, FixedStartTimes: "19:30", Image: "menu-night.jpg"),
            new("personal", "パーソナルヨガ", "体の状態や目的に合わせて、講師とマンツーマンで行います。講師を選べます。", 60, 6000, Image: "menu-personal.jpg"),
            new("stretch", "ショートストレッチ（30分）", "肩・首・腰まわりをほぐす、短めのマンツーマンのコースです。", 30, 2500),
        ],
        SampleNotes =
        [
            null, null, null, "はじめてです。ヨガマットは借りられますか？", "腰痛があるので、やさしめでお願いします。",
            null, "仕事帰りなので数分遅れるかもしれません。", null, "体がかたいのですが大丈夫でしょうか。",
        ],
        ReservationsPerDay = (4, 9),
    };

    private static ShopPreset Salon() => new()
    {
        Key = "salon",
        Label = "美容室",
        Shop = new ShopSetting
        {
            ShopName = "ヘアサロン ことの葉（サンプル）",
            Tagline = "なりたい髪に、ていねいに。スタイリストを選んで予約できます。",
            Description = "セット面4席の、落ち着いたプライベートサロンです。カウンセリングに時間をかけ、お手入れが楽なスタイルをご提案します。ご指名は無料。担当を決めずに予約すると、空いているスタイリストがご案内します。",
            Access = "〇〇線「〇〇駅」西口から徒歩3分（架空）",
            Phone = "03-0000-0000",
            Address = "東京都〇〇区〇〇 4-5-6 1階（架空の住所）",
            NotifyEmail = "salon@example.com",
            StaffLabel = "スタイリスト",
            Theme = "salon",
            SlotIntervalMinutes = 30,
            BookingLeadMinutes = 60,
            MaxDaysAhead = 45,
            ChangeDeadlineHours = 24,
        },
        Hours = Week([DayOfWeek.Tuesday], (T(10), T(20)), (T(9), T(19)), (T(9), T(18))),
        Staff =
        [
            new("佐伯 れん", "店長 / トップスタイリスト", "ショートヘアと、扱いやすいボブが得意。似合わせのご提案はお任せください。", "#b5838d", [DayOfWeek.Tuesday], ["cut", "color", "perm", "treatment", "spa", "bangs"]),
            new("水野 さき", "スタイリスト", "透明感のあるカラーが得意です。白髪ぼかしのご相談も多くいただいています。", "#6d6875", [DayOfWeek.Tuesday, DayOfWeek.Wednesday], ["cut", "color", "treatment", "spa", "bangs"]),
            new("高田 けい", "スタイリスト", "メンズカットとパーマ担当。朝のセットが楽になるスタイルを作ります。", "#457b9d", [DayOfWeek.Tuesday, DayOfWeek.Thursday], ["cut", "perm", "spa", "bangs"]),
            new("小野 ひなた", "ジュニアスタイリスト", "ヘッドスパと前髪カットを担当しています。リラックスしたい日にどうぞ。", "#e09f3e", [DayOfWeek.Tuesday, DayOfWeek.Friday], ["spa", "bangs"]),
        ],
        Menus =
        [
            new("cut", "カット（シャンプー・ブロー込み）", "カウンセリングから仕上げまで。", 60, 4800, Image: "menu-cut.jpg"),
            new("color", "カット＋カラー", "透明感カラー・白髪ぼかしも。根元だけのリタッチもご相談ください。", 120, 10800, Image: "menu-color.jpg"),
            new("perm", "カット＋パーマ", "ふんわり・ニュアンスパーマ。朝のセットが楽になります。", 150, 12800),
            new("treatment", "髪質改善トリートメント", "うねり・パサつきが気になる方に。カットなしでもご予約できます。", 90, 8800, Image: "menu-treatment.jpg"),
            new("spa", "ヘッドスパ（45分＋お仕上げ）", "頭皮をほぐして、すっきり。眠ってしまう方も多いコースです。", 60, 4400),
            new("bangs", "前髪カット", "前髪だけ整えたいときに。", 30, 1100),
        ],
        SampleNotes =
        [
            null, null, "前回と同じ長さでお願いします。", "白髪が気になってきました。", null,
            "肩くらいまで切りたいです。", null, "子どもを連れて行っても大丈夫ですか？", null,
        ],
        ReservationsPerDay = (5, 10),
        UseChannels = true,
    };

    private static ShopPreset Seitai() => new()
    {
        Key = "seitai",
        Label = "整体院",
        Shop = new ShopSetting
        {
            ShopName = "ひだまり整体院（サンプル）",
            Tagline = "肩こり・腰痛・姿勢のお悩みに。完全予約制で、待ち時間なし。",
            Description = "ボキボキしない、やさしい整体です。初回はお体の状態をていねいにお聞きし、検査をしてから施術します。女性の施術者も在籍。平日は夜8時まで、土曜も営業しています。",
            Access = "〇〇線「〇〇駅」南口から徒歩7分・駐車場2台あり（架空）",
            Phone = "03-0000-0000",
            Address = "東京都〇〇区〇〇 7-8-9（架空の住所）",
            NotifyEmail = "clinic@example.com",
            StaffLabel = "施術者",
            Theme = "seitai",
            SlotIntervalMinutes = 30,
            BookingLeadMinutes = 120,
            MaxDaysAhead = 30,
            ChangeDeadlineHours = 24,
        },
        Hours = Week([DayOfWeek.Sunday], (T(10), T(20)), (T(9), T(17)), (T(9), T(17))),
        Staff =
        [
            new("長尾 たける", "院長", "施術歴18年。スポーツのけが・ぎっくり腰など、つらい痛みのご相談をお受けしています。", "#2a9d8f", [DayOfWeek.Sunday, DayOfWeek.Thursday], ["first", "standard", "neck", "back", "short"]),
            new("片山 なつみ", "施術者", "産後の骨盤ケアを担当。女性の施術者をご希望の方はご指名ください。", "#e76f51", [DayOfWeek.Sunday, DayOfWeek.Wednesday], ["first", "standard", "neck", "back", "short", "postnatal"]),
        ],
        Menus =
        [
            new("first", "【初回】カウンセリング＋整体", "はじめての方はこちら。お悩みのお聞き取り・姿勢の検査・施術・セルフケアのご案内まで。", 90, 4980, Image: "menu-first.jpg"),
            new("standard", "整体（全身）", "2回目以降の方の基本のコースです。", 60, 5500, Image: "menu-standard.jpg"),
            new("neck", "肩こり・首のコース", "デスクワーク・スマホで固まった首肩をていねいにゆるめます。", 60, 5500),
            new("back", "腰痛・骨盤のコース", "腰の重さ・骨盤のゆがみが気になる方に。", 60, 5500, Image: "menu-back.jpg"),
            new("short", "ショート整体（30分）", "気になるところだけ、短時間で。", 30, 3300),
            new("postnatal", "産後の骨盤ケア", "産後2か月から。お子さま連れも歓迎です（女性の施術者が担当）。", 60, 6000),
        ],
        SampleNotes =
        [
            null, "右の腰が痛いです。", null, "デスクワークで首がつらいです。", null,
            "前回より楽になりました。", null, "ぎっくり腰になりかけています。", "初めてです。駐車場は使えますか？",
        ],
        ReservationsPerDay = (4, 8),
        UseChannels = true,
    };
}
