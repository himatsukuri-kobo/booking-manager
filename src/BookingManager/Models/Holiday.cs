namespace BookingManager.Models;

/// <summary>臨時休業日（年末年始・お盆など、曜日の定休日とは別の休み）。</summary>
public class Holiday
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string? Note { get; set; }
}
