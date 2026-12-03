namespace BookingManager.Models;

/// <summary>曜日ごとの営業時間。IsClosed が true の曜日は定休日。</summary>
public class BusinessHour
{
    public int Id { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public bool IsClosed { get; set; }
    public TimeOnly OpenTime { get; set; } = new(10, 0);
    public TimeOnly CloseTime { get; set; } = new(18, 0);
}
