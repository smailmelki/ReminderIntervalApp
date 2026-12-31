#if ANDROID
using Android.Content;
#endif

using ReminderIntervalApp.Models;

namespace ReminderIntervalApp.Services;

/// <summary>
/// Unified persistent settings store shared across the MAUI UI and native Android receivers/services.
/// </summary>
public static class ReminderSettingsStore
{
    public const string PrefsName = "com.melki.reminderinterval.settings";
    public const string ActionStateChanged = "com.melki.reminderinterval.STATE_CHANGED";

    private const string KeyActive = "reminder_active";
    private const string KeyIntervalMinutes = "interval_minutes";
    private const string KeyNextAlarmUtcMs = "next_alarm_utc_ms";
    private const string KeySoundId = "selected_sound_id";
    private const string KeyCustomSoundPath = "custom_sound_path";
    private const string KeyCustomSoundName = "custom_sound_name";
    private const string KeyVolume = "sound_volume";
    private const string KeyRepeatCount = "sound_repeat_count";
    private const string KeyActiveWindowEnabled = "active_window_enabled";
    private const string KeyActiveWindowStartMinutes = "active_window_start_minutes";
    private const string KeyActiveWindowEndMinutes = "active_window_end_minutes";

    public const int MinIntervalMinutes = 1;
    public const int MaxIntervalMinutes = 1440;
    public const int DefaultIntervalMinutes = 15;
    public const float DefaultVolume = 0.85f;
    public const int DefaultRepeatCount = 2;
    public const int MinutesPerDay = 1440;
    public const bool DefaultActiveWindowEnabled = false;
    public const int DefaultActiveWindowStartMinutes = 8 * 60;  // 08:00
    public const int DefaultActiveWindowEndMinutes = 22 * 60;   // 22:00

    public static readonly TimeSpan AlarmLeadTolerance = TimeSpan.FromSeconds(10);

    public static int ClampInterval(int minutes) =>
        Math.Clamp(minutes, MinIntervalMinutes, MaxIntervalMinutes);

    public static float ClampVolume(float volume) =>
        Math.Clamp(volume, 0.05f, 1.0f);

    public static int ClampRepeatCount(int count) =>
        Math.Clamp(count, 1, 10);

    public static int ClampMinuteOfDay(int minutes) =>
        Math.Clamp(minutes, 0, MinutesPerDay - 1);

    public static int ToMinuteOfDay(TimeSpan time)
    {
        int total = (int)time.TotalMinutes % MinutesPerDay;
        return total < 0 ? total + MinutesPerDay : total;
    }

    public static TimeSpan FromMinuteOfDay(int minutes) =>
        TimeSpan.FromMinutes(ClampMinuteOfDay(minutes));

    public static bool IsFullDayWindow(int startMinutes, int endMinutes) =>
        ClampMinuteOfDay(startMinutes) == ClampMinuteOfDay(endMinutes);

    public static bool IsOvernightWindow(int startMinutes, int endMinutes) =>
        ClampMinuteOfDay(startMinutes) > ClampMinuteOfDay(endMinutes);

    /// <summary>
    /// Checks whether a local time of day falls within [startMinutes, endMinutes).
    /// Supports both daytime windows (e.g. 08:00-22:00) and overnight windows (e.g. 22:00-06:00).
    /// When start == end, the full 24-hour day is active.
    /// </summary>
    public static bool IsWithinActiveWindow(
        TimeSpan localTimeOfDay,
        int startMinutes,
        int endMinutes,
        TimeSpan? leadTolerance = null)
    {
        int clampedStart = ClampMinuteOfDay(startMinutes);
        int clampedEnd = ClampMinuteOfDay(endMinutes);

        if (clampedStart == clampedEnd)
            return true;

        var start = TimeSpan.FromMinutes(clampedStart);
        var end = TimeSpan.FromMinutes(clampedEnd);

        var tod = TimeSpan.FromTicks(localTimeOfDay.Ticks % TimeSpan.TicksPerDay);
        if (tod < TimeSpan.Zero)
            tod += TimeSpan.FromDays(1);

        if (leadTolerance.HasValue && leadTolerance.Value > TimeSpan.Zero)
        {
            var effectiveStart = start - leadTolerance.Value;
            if (effectiveStart < TimeSpan.Zero)
                effectiveStart += TimeSpan.FromDays(1);

            if (effectiveStart < start)
            {
                if (tod >= effectiveStart && tod < start)
                    return true;
            }
            else if (tod >= effectiveStart || tod < start)
            {
                return true;
            }
        }

        if (clampedStart < clampedEnd)
            return tod >= start && tod < end;

        return tod >= start || tod < end;
    }

    public static bool IsWithinActiveWindowAtUtc(
        long utcMs,
        bool windowEnabled,
        int startMinutes,
        int endMinutes,
        TimeZoneInfo? timeZone = null,
        TimeSpan? leadTolerance = null)
    {
        if (!windowEnabled || IsFullDayWindow(startMinutes, endMinutes))
            return true;

        var tz = timeZone ?? TimeZoneInfo.Local;
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(utcMs), tz);
        return IsWithinActiveWindow(local.TimeOfDay, startMinutes, endMinutes, leadTolerance);
    }

    public static long ComputeNextUtcMs(int intervalMinutes, DateTimeOffset? fromUtc = null)
    {
        var baseTime = fromUtc ?? DateTimeOffset.UtcNow;
        return baseTime.AddMinutes(ClampInterval(intervalMinutes)).ToUnixTimeMilliseconds();
    }

    public static long ComputeNextUtcMs(
        int intervalMinutes,
        bool windowEnabled,
        int startMinutes,
        int endMinutes,
        DateTimeOffset? fromUtc = null,
        TimeZoneInfo? timeZone = null,
        bool alignStartIfCurrentlyOutside = false)
    {
        var baseTime = fromUtc ?? DateTimeOffset.UtcNow;

        if (!windowEnabled || IsFullDayWindow(startMinutes, endMinutes))
            return baseTime.AddMinutes(ClampInterval(intervalMinutes)).ToUnixTimeMilliseconds();

        var tz = timeZone ?? TimeZoneInfo.Local;
        int clampedStart = ClampMinuteOfDay(startMinutes);
        int clampedEnd = ClampMinuteOfDay(endMinutes);

        if (alignStartIfCurrentlyOutside)
        {
            var baseLocal = TimeZoneInfo.ConvertTime(baseTime, tz);
            if (!IsWithinActiveWindow(baseLocal.TimeOfDay, clampedStart, clampedEnd))
                return GetNextWindowStartUtcMs(baseTime, clampedStart, clampedEnd, tz);
        }

        var candidateUtc = baseTime.AddMinutes(ClampInterval(intervalMinutes));
        var candidateLocal = TimeZoneInfo.ConvertTime(candidateUtc, tz);

        if (IsWithinActiveWindow(candidateLocal.TimeOfDay, clampedStart, clampedEnd))
            return candidateUtc.ToUnixTimeMilliseconds();

        return GetNextWindowStartUtcMs(candidateUtc, clampedStart, clampedEnd, tz);
    }

    public static long GetNextWindowStartUtcMs(
        DateTimeOffset referenceUtc,
        int startMinutes,
        int endMinutes,
        TimeZoneInfo? timeZone = null)
    {
        var tz = timeZone ?? TimeZoneInfo.Local;
        int clampedStart = ClampMinuteOfDay(startMinutes);
        int clampedEnd = ClampMinuteOfDay(endMinutes);

        if (clampedStart == clampedEnd)
            return referenceUtc.ToUnixTimeMilliseconds();

        var refLocal = TimeZoneInfo.ConvertTime(referenceUtc, tz);
        var startTod = TimeSpan.FromMinutes(clampedStart);
        var nextStartDate = refLocal.TimeOfDay < startTod
            ? refLocal.Date
            : refLocal.Date.AddDays(1);

        var localUnspecified = AdjustIfInvalidLocalTime(
            DateTime.SpecifyKind(nextStartDate.AddMinutes(clampedStart), DateTimeKind.Unspecified),
            tz);

        var nextStartUtc = new DateTimeOffset(localUnspecified, tz.GetUtcOffset(localUnspecified)).ToUniversalTime();

        if (nextStartUtc <= referenceUtc)
        {
            var tomorrowUnspecified = AdjustIfInvalidLocalTime(
                DateTime.SpecifyKind(nextStartDate.AddDays(1).AddMinutes(clampedStart), DateTimeKind.Unspecified),
                tz);
            nextStartUtc = new DateTimeOffset(tomorrowUnspecified, tz.GetUtcOffset(tomorrowUnspecified)).ToUniversalTime();
        }

        return nextStartUtc.ToUnixTimeMilliseconds();
    }

    private static DateTime AdjustIfInvalidLocalTime(DateTime localUnspecified, TimeZoneInfo tz)
    {
        int guard = 0;
        while (tz.IsInvalidTime(localUnspecified) && guard < 180)
        {
            localUnspecified = localUnspecified.AddMinutes(1);
            guard++;
        }
        return localUnspecified;
    }

#if ANDROID
    private static ISharedPreferences GetPrefs(Context? context = null)
    {
        var ctx = context ?? Android.App.Application.Context;
        return ctx.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
    }

    public static bool GetIsActive(Context? context = null) =>
        GetPrefs(context).GetBoolean(KeyActive, false);

    public static void SetIsActive(bool active, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutBoolean(KeyActive, active)!.Apply();
    }

    public static int GetIntervalMinutes(Context? context = null) =>
        ClampInterval(GetPrefs(context).GetInt(KeyIntervalMinutes, DefaultIntervalMinutes));

    public static void SetIntervalMinutes(int minutes, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutInt(KeyIntervalMinutes, ClampInterval(minutes))!.Apply();
    }

    public static long GetNextAlarmUtcMs(Context? context = null) =>
        GetPrefs(context).GetLong(KeyNextAlarmUtcMs, 0L);

    public static void SetNextAlarmUtcMs(long utcMs, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutLong(KeyNextAlarmUtcMs, utcMs)!.Apply();
    }

    public static void ClearNextAlarmUtcMs(Context? context = null)
    {
        GetPrefs(context).Edit()!.Remove(KeyNextAlarmUtcMs)!.Apply();
    }

    public static string GetSelectedSoundId(Context? context = null)
    {
        var id = GetPrefs(context).GetString(KeySoundId, SoundCatalog.DefaultSoundId);
        return string.IsNullOrWhiteSpace(id) ? SoundCatalog.DefaultSoundId : id;
    }

    public static void SetSelectedSoundId(string soundId, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutString(KeySoundId, soundId)!.Apply();
    }

    public static string GetCustomSoundPath(Context? context = null) =>
        GetPrefs(context).GetString(KeyCustomSoundPath, string.Empty) ?? string.Empty;

    public static string GetCustomSoundName(Context? context = null) =>
        GetPrefs(context).GetString(KeyCustomSoundName, string.Empty) ?? string.Empty;

    public static void SetCustomSound(string path, string displayName, Context? context = null)
    {
        GetPrefs(context).Edit()!
            .PutString(KeyCustomSoundPath, path)!
            .PutString(KeyCustomSoundName, displayName)!
            .PutString(KeySoundId, SoundCatalog.CustomSoundId)!
            .Apply();
    }

    public static float GetVolume(Context? context = null) =>
        ClampVolume(GetPrefs(context).GetFloat(KeyVolume, DefaultVolume));

    public static void SetVolume(float volume, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutFloat(KeyVolume, ClampVolume(volume))!.Apply();
    }

    public static int GetRepeatCount(Context? context = null) =>
        ClampRepeatCount(GetPrefs(context).GetInt(KeyRepeatCount, DefaultRepeatCount));

    public static void SetRepeatCount(int count, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutInt(KeyRepeatCount, ClampRepeatCount(count))!.Apply();
    }

    public static bool GetActiveWindowEnabled(Context? context = null) =>
        GetPrefs(context).GetBoolean(KeyActiveWindowEnabled, DefaultActiveWindowEnabled);

    public static void SetActiveWindowEnabled(bool enabled, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutBoolean(KeyActiveWindowEnabled, enabled)!.Apply();
    }

    public static int GetActiveWindowStartMinutes(Context? context = null) =>
        ClampMinuteOfDay(GetPrefs(context).GetInt(KeyActiveWindowStartMinutes, DefaultActiveWindowStartMinutes));

    public static void SetActiveWindowStartMinutes(int minutes, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutInt(KeyActiveWindowStartMinutes, ClampMinuteOfDay(minutes))!.Apply();
    }

    public static int GetActiveWindowEndMinutes(Context? context = null) =>
        ClampMinuteOfDay(GetPrefs(context).GetInt(KeyActiveWindowEndMinutes, DefaultActiveWindowEndMinutes));

    public static void SetActiveWindowEndMinutes(int minutes, Context? context = null)
    {
        GetPrefs(context).Edit()!.PutInt(KeyActiveWindowEndMinutes, ClampMinuteOfDay(minutes))!.Apply();
    }

    public static long ComputeNextUtcMsFromSettings(
        Context? context = null,
        DateTimeOffset? fromUtc = null,
        bool alignStartIfCurrentlyOutside = false)
    {
        int intervalMinutes = GetIntervalMinutes(context);
        bool windowEnabled = GetActiveWindowEnabled(context);
        int startMinutes = GetActiveWindowStartMinutes(context);
        int endMinutes = GetActiveWindowEndMinutes(context);
        return ComputeNextUtcMs(
            intervalMinutes,
            windowEnabled,
            startMinutes,
            endMinutes,
            fromUtc,
            TimeZoneInfo.Local,
            alignStartIfCurrentlyOutside);
    }

    public static bool IsNowWithinActiveWindow(Context? context = null, TimeSpan? leadTolerance = null)
    {
        bool windowEnabled = GetActiveWindowEnabled(context);
        int startMinutes = GetActiveWindowStartMinutes(context);
        int endMinutes = GetActiveWindowEndMinutes(context);
        long nowUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return IsWithinActiveWindowAtUtc(nowUtcMs, windowEnabled, startMinutes, endMinutes, TimeZoneInfo.Local, leadTolerance);
    }

    public static void NotifyStateChanged(Context? context = null)
    {
        var ctx = context ?? Android.App.Application.Context;
        var intent = new Intent(ActionStateChanged);
        intent.SetPackage(ctx.PackageName);
        ctx.SendBroadcast(intent);
    }
#endif
}
