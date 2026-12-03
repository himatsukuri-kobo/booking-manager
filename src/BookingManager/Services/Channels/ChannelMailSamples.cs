using BookingManager.Models;

namespace BookingManager.Services.Channels;

/// <summary>
/// デモ用の通知メール（**架空の書式**）。「お試しの取り込み」とテストで使う。
/// 実際の通知メールの書式とは違う。本物のメールは、お店に届いたものを「取り込みテスト」に貼って確かめる。
/// </summary>
public static class ChannelMailSamples
{
    public sealed record Sample(string Subject, string Body)
    {
        public string Text => $"件名: {Subject}\n\n{Body}";
    }

    public static Sample Build(ReservationSource source, ExternalMailKind kind, string externalId, DateTime start, string menu, int price,
        string customerName, string? staffName, string shopName, DateTime? newStart = null)
    {
        var date = $"{start:yyyy年M月d日}({Fmt.Day(start.DayOfWeek)}) {start:H:mm}";
        var staff = staffName ?? "指名なし";
        return source switch
        {
            ReservationSource.HotPepper => new Sample(
                kind switch
                {
                    ExternalMailKind.Cancel => $"【ホットペッパービューティー】予約キャンセルのお知らせ（{customerName}様）",
                    ExternalMailKind.Change => $"【ホットペッパービューティー】予約変更のお知らせ（{customerName}様）",
                    _ => $"【ホットペッパービューティー】新規予約のお知らせ（{customerName}様）",
                },
                $"""
                {shopName} ご担当者様

                ホットペッパービューティー（デモ用の架空の書式）から、{(kind == ExternalMailKind.Cancel ? "予約のキャンセル" : kind == ExternalMailKind.Change ? "予約の変更" : "新しい予約")}がありました。

                ■予約番号：{externalId}
                ■お客様名：{customerName}（デモ）様
                ■来店日時：{date}
                {(newStart is { } ns ? $"■変更後の来店日時：{ns:yyyy年M月d日}({Fmt.Day(ns.DayOfWeek)}) {ns:H:mm}\n" : "")}■メニュー：{menu}
                ■スタッフ：{staff}
                ■合計金額：{price:N0}円

                ※ このメールはデモで作った架空の通知メールです。
                """),
            ReservationSource.Rakuten => new Sample(
                kind switch
                {
                    ExternalMailKind.Cancel => "[楽天ビューティ] 予約がキャンセルされました",
                    ExternalMailKind.Change => "[楽天ビューティ] 予約が変更されました",
                    _ => "[楽天ビューティ] 予約が入りました",
                },
                $"""
                楽天ビューティ（デモ用の架空の書式）からのお知らせです。

                【予約ID】{externalId}
                【ご予約日時】{date}〜
                {(newStart is { } ns2 ? $"【変更後の来店日時】{ns2:yyyy/MM/dd HH:mm}\n" : "")}【コース】{menu}
                【担当】{staff}
                【予約者名】{customerName} 様
                【料金】{price:N0}円

                ※ このメールはデモで作った架空の通知メールです。
                """),
            _ => throw new ArgumentOutOfRangeException(nameof(source)),
        };
    }
}
