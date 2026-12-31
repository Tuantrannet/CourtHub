using CourtHub.Api.Domain;
using CourtHub.Api.Scheduling;

namespace CourtHub.Api.Tests;

public sealed class PriceCalculatorTests
{
    private static PricingRule Rule(int fromHour, int toHour, decimal price) =>
        new() { From = fromHour * 60, To = toHour * 60, PricePerHour = price };

    private static readonly PricingRule[] Weekday = [Rule(6, 17, 80_000), Rule(17, 22, 120_000)];
    private static readonly PricingRule[] Weekend = [Rule(6, 22, 150_000)];

    [Theory]
    [InlineData(8, 0, 9, 0, 80_000)]
    [InlineData(18, 0, 20, 0, 240_000)]
    [InlineData(16, 0, 18, 0, 200_000)] // one hour at each rate
    [InlineData(16, 30, 18, 0, 160_000)] // half an hour, then a full hour
    [InlineData(16, 0, 17, 0, 80_000)] // ends exactly where the next band starts
    public void Weekday_price_follows_the_bands(int h1, int m1, int h2, int m2, decimal expected) =>
        Assert.Equal(expected, PriceCalculator.Calculate(Weekday, h1 * 60 + m1, h2 * 60 + m2));

    [Fact]
    public void Weekend_has_its_own_price() => Assert.Equal(300_000m, PriceCalculator.Calculate(Weekend, 16 * 60, 18 * 60));

    [Fact]
    public void Odd_prices_are_rounded_once_at_the_end() =>
        Assert.Equal(50.01m, PriceCalculator.Calculate([Rule(0, 24, 33.34m)], 0, 90));

    [Fact]
    public void Uncovered_or_doubly_covered_time_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => PriceCalculator.Calculate(Weekday, 21 * 60, 23 * 60));
        Assert.Throws<InvalidOperationException>(() => PriceCalculator.Calculate([Rule(6, 10, 1), Rule(8, 12, 1)], 7 * 60, 9 * 60));
        Assert.Throws<ArgumentException>(() => PriceCalculator.Calculate(Weekday, 600, 600));
    }
}
