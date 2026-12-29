using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Service.Helpers;

public static class RecurringRuleOccurrenceCalculator
{
    public static IReadOnlyList<DateOnly> GetOccurrences(
        RecurringRule rule,
        DateOnly rangeStart,
        DateOnly rangeEnd,
        IStringLocalizer<ResponseStrings> responseLocalizer
    )
    {
        if (rangeEnd < rangeStart || !rule.IsActive || rule.EndDate < rangeStart)
        {
            return [];
        }

        var start = Max(rangeStart, rule.StartDate);
        var end = Min(rangeEnd, rule.EndDate ?? rangeEnd);
        if (end < start)
        {
            return [];
        }

        var cadence = RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer);
        return GetOccurrences(rule.StartDate, start, end, cadence, responseLocalizer);
    }

    internal static IReadOnlyList<DateOnly> GetOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        RecurringCadence cadence,
        IStringLocalizer<ResponseStrings> responseLocalizer
    )
    {
        var isPerUnit = cadence.Mode == RecurringCadenceModeValues.PerUnit;
        var occurrences = cadence.Unit switch
        {
            RecurringCadenceUnitValues.Day => GetDayOccurrences(
                anchor,
                start,
                end,
                isPerUnit ? 1 : cadence.Interval
            ),
            RecurringCadenceUnitValues.Week => isPerUnit
                ? GetWeeklyPerUnitOccurrences(anchor, start, end, cadence.Interval)
                : GetDayOccurrences(anchor, start, end, (long)cadence.Interval * 7),
            RecurringCadenceUnitValues.Month => isPerUnit
                ? GetMonthlyPerUnitOccurrences(anchor, start, end, cadence.Interval)
                : GetMonthlyOccurrences(anchor, start, end, cadence.Interval),
            RecurringCadenceUnitValues.Year => isPerUnit
                ? GetYearlyPerUnitOccurrences(anchor, start, end, cadence.Interval)
                : GetYearlyOccurrences(anchor, start, end, cadence.Interval),
            _ => throw new RecurringCadenceValidationException(
                responseLocalizer["RecurringCadenceUnsupportedUnitError"]
            ),
        };

        return occurrences.Distinct().OrderBy(date => date).ToList();
    }

    /// <summary>
    /// Gets roughly how many days there are between due dates.
    /// </summary>
    internal static double GetGapDays(RecurringCadence cadence)
    {
        var unitDays = cadence.Unit switch
        {
            RecurringCadenceUnitValues.Day => 1.0,
            RecurringCadenceUnitValues.Week => 7.0,
            RecurringCadenceUnitValues.Month => 30.0,
            _ => 365.0,
        };
        return cadence.Mode == RecurringCadenceModeValues.PerUnit
            ? unitDays / cadence.Interval
            : unitDays * cadence.Interval;
    }

    /// <summary>
    /// Gets the last due date on or before a date. The rule's end date is ignored, so this also
    /// tells when the payment after the final one would have been due.
    /// </summary>
    internal static DateOnly? GetLatestOccurrence(
        RecurringRule rule,
        DateOnly date,
        IStringLocalizer<ResponseStrings> responseLocalizer
    )
    {
        if (date < rule.StartDate)
        {
            return null;
        }

        var cadence = RecurringCadenceSerializer.Deserialize(rule.Cadence, responseLocalizer);
        var start = Max(rule.StartDate, AddDays(date, -GetSearchDays(cadence)));
        return GetOccurrences(rule.StartDate, start, date, cadence, responseLocalizer)
            .Select(occurrence => (DateOnly?)occurrence)
            .LastOrDefault();
    }

    /// <summary>
    /// Gets how many days to search to be sure to include at least one due date.
    /// </summary>
    internal static int GetSearchDays(RecurringCadence cadence)
    {
        var unitDays = cadence.Unit switch
        {
            RecurringCadenceUnitValues.Day => 1L,
            RecurringCadenceUnitValues.Week => 7L,
            RecurringCadenceUnitValues.Month => 31L,
            _ => 366L,
        };
        var units = cadence.Mode == RecurringCadenceModeValues.PerUnit ? 2 : cadence.Interval;
        return (int)Math.Min(DateOnly.MaxValue.DayNumber, unitDays * units);
    }

    internal static DateOnly AddDays(DateOnly date, int days) =>
        DateOnly.FromDayNumber(
            (int)
                Math.Clamp(
                    (long)date.DayNumber + days,
                    DateOnly.MinValue.DayNumber,
                    DateOnly.MaxValue.DayNumber
                )
        );

    private static IReadOnlyList<DateOnly> GetWeeklyPerUnitOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        int occurrencesPerWeek
    )
    {
        var firstWeekIndex = (start.DayNumber - anchor.DayNumber) / 7;
        var weekStartDay = (long)anchor.DayNumber + firstWeekIndex * 7L;
        var occurrences = new List<DateOnly>();

        while (weekStartDay <= end.DayNumber)
        {
            for (var occurrenceIndex = 0; occurrenceIndex < occurrencesPerWeek; occurrenceIndex++)
            {
                var occurrenceDay = weekStartDay + occurrenceIndex * 7L / occurrencesPerWeek;
                if (occurrenceDay >= start.DayNumber && occurrenceDay <= end.DayNumber)
                {
                    occurrences.Add(DateOnly.FromDayNumber((int)occurrenceDay));
                }
            }

            weekStartDay += 7;
        }

        return occurrences;
    }

    private static IReadOnlyList<DateOnly> GetMonthlyPerUnitOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        int occurrencesPerMonth
    )
    {
        var occurrences = new List<DateOnly>();
        var monthIndex = GetMonthIndex(start);
        var endMonthIndex = GetMonthIndex(end);

        while (monthIndex <= endMonthIndex)
        {
            var month = GetDateFromMonthIndex(monthIndex);
            var daysInMonth = DateTime.DaysInMonth(month.Year, month.Month);
            var anchorDay = Math.Min(anchor.Day, daysInMonth) - 1;

            for (var occurrenceIndex = 0; occurrenceIndex < occurrencesPerMonth; occurrenceIndex++)
            {
                var day =
                    (anchorDay + occurrenceIndex * daysInMonth / occurrencesPerMonth) % daysInMonth
                    + 1;
                var occurrence = new DateOnly(month.Year, month.Month, day);
                if (occurrence >= start && occurrence <= end)
                {
                    occurrences.Add(occurrence);
                }
            }

            monthIndex++;
        }

        return occurrences;
    }

    private static IReadOnlyList<DateOnly> GetYearlyPerUnitOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        int occurrencesPerYear
    )
    {
        var occurrences = new List<DateOnly>();
        for (var year = start.Year; year <= end.Year; year++)
        {
            var daysInYear = DateTime.IsLeapYear(year) ? 366 : 365;
            var anchorDate = new DateOnly(
                year,
                anchor.Month,
                Math.Min(anchor.Day, DateTime.DaysInMonth(year, anchor.Month))
            );
            var anchorDay = anchorDate.DayOfYear - 1;

            for (var occurrenceIndex = 0; occurrenceIndex < occurrencesPerYear; occurrenceIndex++)
            {
                var dayOfYear =
                    (anchorDay + occurrenceIndex * daysInYear / occurrencesPerYear) % daysInYear;
                var occurrence = new DateOnly(year, 1, 1).AddDays(dayOfYear);
                if (occurrence >= start && occurrence <= end)
                {
                    occurrences.Add(occurrence);
                }
            }
        }

        return occurrences;
    }

    private static IReadOnlyList<DateOnly> GetDayOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        long intervalDays
    )
    {
        var daysSinceAnchor = (long)start.DayNumber - anchor.DayNumber;
        var daysUntilOccurrence = (intervalDays - (daysSinceAnchor % intervalDays)) % intervalDays;
        var occurrenceDay = (long)start.DayNumber + daysUntilOccurrence;
        var occurrences = new List<DateOnly>();

        while (occurrenceDay <= end.DayNumber)
        {
            occurrences.Add(DateOnly.FromDayNumber((int)occurrenceDay));
            occurrenceDay += intervalDays;
        }

        return occurrences;
    }

    private static IReadOnlyList<DateOnly> GetMonthlyOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        int intervalMonths
    )
    {
        var occurrences = new List<DateOnly>();
        var anchorMonth = GetMonthIndex(anchor);
        var startMonth = GetMonthIndex(start);
        var endMonth = GetMonthIndex(end);
        var monthsSinceAnchor = startMonth - anchorMonth;
        var monthsUntilOccurrence =
            (intervalMonths - (monthsSinceAnchor % intervalMonths)) % intervalMonths;
        var monthIndex = startMonth + monthsUntilOccurrence;

        while (monthIndex <= endMonth)
        {
            var month = GetDateFromMonthIndex(monthIndex);
            var day = Math.Min(anchor.Day, DateTime.DaysInMonth(month.Year, month.Month));
            var occurrence = new DateOnly(month.Year, month.Month, day);
            if (occurrence >= start && occurrence <= end)
            {
                occurrences.Add(occurrence);
            }
            monthIndex += intervalMonths;
        }

        return occurrences;
    }

    private static IReadOnlyList<DateOnly> GetYearlyOccurrences(
        DateOnly anchor,
        DateOnly start,
        DateOnly end,
        int intervalYears
    )
    {
        var occurrences = new List<DateOnly>();
        var yearsSinceAnchor = start.Year - anchor.Year;
        var yearsUntilOccurrence =
            (intervalYears - (yearsSinceAnchor % intervalYears)) % intervalYears;
        var year = (long)start.Year + yearsUntilOccurrence;
        while (year <= end.Year)
        {
            var day = Math.Min(anchor.Day, DateTime.DaysInMonth((int)year, anchor.Month));
            var occurrence = new DateOnly((int)year, anchor.Month, day);
            if (occurrence >= start && occurrence <= end)
            {
                occurrences.Add(occurrence);
            }
            year += intervalYears;
        }

        return occurrences;
    }

    private static long GetMonthIndex(DateOnly date) => (long)date.Year * 12 + date.Month - 1;

    private static DateOnly GetDateFromMonthIndex(long monthIndex)
    {
        var year = (int)(monthIndex / 12);
        var month = (int)(monthIndex % 12 + 1);
        return new DateOnly(year, month, 1);
    }

    private static DateOnly Max(DateOnly first, DateOnly second) => first > second ? first : second;

    private static DateOnly Min(DateOnly first, DateOnly second) => first < second ? first : second;
}
