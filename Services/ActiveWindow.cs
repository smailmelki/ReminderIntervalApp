namespace ReminderIntervalApp.Services;

/// <summary>
/// Daily time window (local time, minutes since midnight) in which reminders are allowed.
/// Supports windows that cross midnight (e.g. 22:00 → 06:00). Start == End means all day.
/// </summary>
public readonly record struct ActiveWindow(bool Enabled, int StartMinute, int EndMinute)
{
    public bool Contains(DateTime local)
    {
        if (!Enabled || StartMinute == EndMinute)
            return true;

        int now = local.Hour * 60 + local.Minute;

        return StartMinute < EndMinute
            ? now >= StartMinute && now <= EndMinute
            : now >= StartMinute || now <= EndMinute;
    }

    /// <summary>Returns now + interval, or the next window opening if that falls outside the window.</summary>
    public DateTimeOffset NextAlarm(DateTimeOffset nowUtc, int intervalMinutes, TimeZoneInfo zone)
    {
        var candidate = nowUtc.AddMinutes(intervalMinutes);
        var local = TimeZoneInfo.ConvertTime(candidate, zone).DateTime;

        if (Contains(local))
            return candidate;

        // Search from "now" so an opening between now and the candidate is not skipped.
        var localNow = TimeZoneInfo.ConvertTime(nowUtc, zone).DateTime;
        var opening = localNow.Date.AddMinutes(StartMinute);
        if (opening <= localNow)
            opening = opening.AddDays(1);

        if (zone.IsInvalidTime(opening))
            opening = opening.AddHours(1); // DST gap

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(opening, zone), TimeSpan.Zero);
    }
}
