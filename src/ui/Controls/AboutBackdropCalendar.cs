using System;
using System.Globalization;

namespace Nikse.SubtitleEdit.Controls;

internal enum AboutBackdropHoliday
{
    None,
    Easter,
    Halloween,
    Christmas,
    NewYear,
    LunarNewYear,
}

internal static class AboutBackdropCalendar
{
    internal static AboutBackdropHoliday GetHoliday(DateTime date) => date switch
    {
        { Month: 12, Day: 31 } or { Month: 1, Day: 1 } => AboutBackdropHoliday.NewYear,
        { Month: 12, Day: >= 24 and <= 26 } => AboutBackdropHoliday.Christmas,
        { Month: 10, Day: 31 } => AboutBackdropHoliday.Halloween,
        { Month: 3 or 4 } when date.Date == GregorianEaster(date.Year) => AboutBackdropHoliday.Easter,
        { Month: 1 or 2 } when IsLunarNewYear(date) => AboutBackdropHoliday.LunarNewYear,
        _ => AboutBackdropHoliday.None,
    };

    private static bool IsLunarNewYear(DateTime date)
    {
        var calendar = new ChineseLunisolarCalendar();
        return date >= calendar.MinSupportedDateTime && date <= calendar.MaxSupportedDateTime &&
            calendar.GetMonth(date) == 1 && calendar.GetDayOfMonth(date) == 1;
    }

    private static DateTime GregorianEaster(int year)
    {
        // Oudin's Gregorian Easter calculation, as published by the US Naval Observatory.
        var century = year / 100;
        var lunarCycle = year % 19;
        var correction = (century - 17) / 25;
        var epact = (century - century / 4 - (century - correction) / 3 + 19 * lunarCycle + 15) % 30;
        epact -= epact / 28 * (1 - epact / 28 * (29 / (epact + 1)) * ((21 - lunarCycle) / 11));
        var weekday = (year + year / 4 + epact + 2 - century + century / 4) % 7;
        var offset = epact - weekday;
        var month = 3 + (offset + 40) / 44;
        return new DateTime(year, month, offset + 28 - 31 * (month / 4));
    }
}
