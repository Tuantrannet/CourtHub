using CourtHub.Api.Domain;

namespace CourtHub.Api.Scheduling;

public static class PriceCalculator
{
    /// <summary>
    /// Price of [from, to) on one weekday. A booking that spans several price bands pays each band's rate for the
    /// minutes spent in it.
    /// </summary>
    public static decimal Calculate(IEnumerable<PricingRule> rules, int from, int to)
    {
        if (from >= to) throw new ArgumentException("The range must not be empty.");

        var total = 0m;
        var coveredMinutes = 0;
        foreach (var rule in rules)
        {
            var minutes = Math.Min(to, rule.To) - Math.Max(from, rule.From);
            if (minutes <= 0) continue;
            coveredMinutes += minutes;
            total += rule.PricePerHour * minutes / 60;
        }

        // Charging for only part of the time would be silent data corruption, so refuse instead.
        if (coveredMinutes != to - from)
            throw new InvalidOperationException("Pricing rules do not cover the requested time exactly once.");
        return Math.Round(total, 2, MidpointRounding.AwayFromZero);
    }
}
