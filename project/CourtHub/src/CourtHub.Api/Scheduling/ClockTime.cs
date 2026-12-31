using System.Globalization;

namespace CourtHub.Api.Scheduling;

/// <summary>Converts between "HH:mm" (including "24:00") and minutes after midnight.</summary>
public static class ClockTime
{
    public const int EndOfDay = 24 * 60;

    public static bool TryParse(string? text, out int minutes)
    {
        minutes = 0;
        if (text == "24:00")
        {
            minutes = EndOfDay;
            return true;
        }
        if (!TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return false;
        minutes = time.Hour * 60 + time.Minute;
        return true;
    }

    public static string Format(int minutes) => $"{minutes / 60:00}:{minutes % 60:00}";
}
