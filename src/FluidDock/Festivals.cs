using System.Globalization;

namespace FluidDock;

public enum Theme { Christmas, NewYear, ChineseNewYear, HariRaya, Deepavali, Merdeka, Halloween, Rain, Birthday }

/// <summary>Which theme belongs to which days.</summary>
public static class Festivals
{
    public const string Auto = "Auto", Off = "Off";

    public static string Name(Theme theme) => theme switch
    {
        Theme.NewYear => "New Year", Theme.ChineseNewYear => "Chinese New Year", Theme.HariRaya => "Hari Raya", _ => theme.ToString(),
    };

    // Moves with the moon and is announced each year; there is no calendar for it in .NET. The days around it are part of the
    // theme, so a day of difference between countries does not matter.
    private static readonly DateOnly[] DeepavaliDays =
    [
        new(2026, 11, 8), new(2027, 10, 29), new(2028, 10, 17), new(2029, 11, 5), new(2030, 10, 26),
        new(2031, 11, 14), new(2032, 11, 2), new(2033, 10, 22), new(2034, 11, 10), new(2035, 10, 30),
    ];

    private static readonly UmAlQuraCalendar Muslim = new();
    private static readonly ChineseLunisolarCalendar Chinese = new();

    private static bool Fits(Theme theme, DateOnly day)
    {
        var date = day.ToDateTime(TimeOnly.MinValue);
        var (month, of) = (day.Month, day.Day);
        switch (theme)
        {
            case Theme.Christmas: return month == 12 && of is >= 8 and <= 30;
            case Theme.NewYear: return (month == 12 && of == 31) || (month == 1 && of <= 2);
            case Theme.Merdeka: return (month == 8 && of >= 24) || (month == 9 && of is >= 13 and <= 16); // and Malaysia Day
            case Theme.Halloween: return month == 10 && of >= 24;
            case Theme.Deepavali: return DeepavaliDays.Any(d => day >= d.AddDays(-5) && day <= d.AddDays(1));
            case Theme.ChineseNewYear: // a week before, until the fifteenth night
                if (date.AddDays(7) > Chinese.MaxSupportedDateTime) return false;
                return (Chinese.GetMonth(date) == 1 && Chinese.GetDayOfMonth(date) <= 15) || (Chinese.GetMonth(date.AddDays(7)) == 1 && Chinese.GetDayOfMonth(date.AddDays(7)) <= 7);
            case Theme.HariRaya:
                if (date > Muslim.MaxSupportedDateTime) return false;
                return (Muslim.GetMonth(date), Muslim.GetDayOfMonth(date)) is (9, >= 23) or (10, <= 14) or (12, >= 8 and <= 13);
            default: return false;
        }
    }

    /// <summary>When two festivals meet, they take turns by day.</summary>
    public static Theme? On(DateOnly day)
    {
        var fits = Enum.GetValues<Theme>().Where(t => Fits(t, day)).ToList();
        return fits.Count == 0 ? null : fits[day.DayNumber % fits.Count];
    }

    /// <summary>The first other theme after a day.</summary>
    public static (Theme Theme, DateOnly From)? Next(DateOnly day)
    {
        var now = On(day);
        for (var i = 1; i < 400; i++)
            if (On(day.AddDays(i)) is { } next && next != now) return (next, day.AddDays(i));
        return null;
    }

    public static bool IsDay(int day, int month) => month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(2024, month); // a leap year

    /// <summary>Who has a birthday. Somebody born on 29 February has it on the 28th in other years.</summary>
    public static List<string> BirthdaysOn(IEnumerable<Birthday> all, DateOnly day) =>
        all.Where(b => b.Month == day.Month && Math.Min(b.Day, DateTime.DaysInMonth(day.Year, b.Month)) == day.Day).Select(b => b.Name.Trim()).ToList();

    /// <summary>"14/3" or "14-3-2019": the day first. The year is not needed.</summary>
    public static (int Day, int Month)? ParseDay(string text)
    {
        var parts = text.Split(['/', '-', '.', ' '], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length is 2 or 3 && int.TryParse(parts[0], out var day) && int.TryParse(parts[1], out var month) && IsDay(day, month) ? (day, month) : null;
    }

    /// <summary>What the settings ask for on a day. A birthday goes before a festival.</summary>
    public static Theme? Chosen(string setting, DateOnly day, IReadOnlyList<Birthday>? birthdays = null) =>
        setting.Equals(Auto, StringComparison.OrdinalIgnoreCase) ? BirthdaysOn(birthdays ?? [], day).Count > 0 ? Theme.Birthday : On(day)
        : Enum.TryParse<Theme>(setting, true, out var theme) && Enum.IsDefined(theme) ? theme : null;
}
