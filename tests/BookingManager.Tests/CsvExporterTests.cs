using BookingManager.Models;
using BookingManager.Services;

namespace BookingManager.Tests;

public class CsvExporterTests
{
    [Fact]
    public void 見出しと予約が1行ずつ出る()
    {
        var menu = new Menu { Name = "体験", Price = 1000 };
        var r = new Reservation
        {
            Code = "ABCD-EFGH", Menu = menu, StartAt = new DateTime(2026, 12, 9, 10, 0, 0), EndAt = new DateTime(2026, 12, 9, 11, 0, 0),
            CustomerName = "山田 花子", Phone = "090-1234-5678", CreatedAt = new DateTime(2026, 12, 1, 20, 15, 0),
        };

        var lines = CsvExporter.Build([r]).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(2, lines.Length);
        Assert.StartsWith("予約番号,日付,開始,終了,メニュー,料金,担当,指名,人数", lines[0]);
        Assert.Equal("ABCD-EFGH,2026/12/09,10:00,11:00,体験,1000,,,1,山田 花子,090-1234-5678,,,Web,予約中,2026/12/01 20:15", lines[1]);
    }

    [Fact]
    public void 担当_指名_人数_受け方も出る()
    {
        var r = new Reservation
        {
            Code = "ABCD-EFGH", Menu = new Menu { Name = "クラス", Price = 2000 }, Staff = new Staff { Name = "森川 あおい" }, StaffRequested = true,
            PartySize = 2, Source = ReservationSource.Phone, StartAt = new DateTime(2026, 12, 9, 10, 0, 0), EndAt = new DateTime(2026, 12, 9, 11, 0, 0),
            CustomerName = "山田 花子", Phone = "090-1234-5678", CreatedAt = new DateTime(2026, 12, 1, 20, 15, 0),
        };

        var line = CsvExporter.Build([r]).Split("\r\n")[1];

        Assert.Contains(",4000,森川 あおい,指名,2,山田 花子,", line);  // 料金は人数分
        Assert.Contains(",電話,予約中,", line);
    }

    [Theory]
    [InlineData("普通の文字", "普通の文字")]
    [InlineData("カンマ,あり", "\"カンマ,あり\"")]
    [InlineData("\"引用\"", "\"\"\"引用\"\"\"")]
    [InlineData("改行\nあり", "\"改行\nあり\"")]
    [InlineData("=1+1", "'=1+1")]          // Excel で式として動かないようにする
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    public void 値のエスケープ(string input, string expected)
    {
        Assert.Equal(expected, CsvExporter.Escape(input));
    }

    [Fact]
    public void ExcelのためにBOMを付ける()
    {
        var bytes = CsvExporter.ToBytes([]);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
    }
}
