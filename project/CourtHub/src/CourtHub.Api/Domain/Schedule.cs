namespace CourtHub.Api.Domain;

// Times are minutes after local midnight in the club's time zone. Unlike TimeOnly, 1440 can express 24:00.

/// <summary>Opening hours of one weekday. A weekday without a row is closed.</summary>
public sealed class OpeningHours
{
    public Guid ClubId { get; set; }
    public Club Club { get; set; } = null!;
    public DayOfWeek Day { get; set; }
    public int OpensAt { get; set; }
    public int ClosesAt { get; set; }
    public List<PricingRule> Prices { get; set; } = [];
}

/// <summary>Hourly price for part of a weekday. The rules of a day cover its opening hours without gaps.</summary>
public sealed class PricingRule
{
    public Guid ClubId { get; set; }
    public DayOfWeek Day { get; set; }
    public int From { get; set; }
    public int To { get; set; }
    public decimal PricePerHour { get; set; }
}
