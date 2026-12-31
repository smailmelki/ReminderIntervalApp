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

    private const string KeyWindowEnabled = "window_enabled";
    private const string KeyWindowStart = "window_start_minute";
    private const string KeyWindowEnd = "window_end_minute";

    public const int DefaultWindowStart = 7 * 60;
    public const int DefaultWindowEnd = 21 * 60;

    public const int MinIntervalMinutes = 1;
    public const int MaxIntervalMinutes = 1440;
    public const int DefaultIntervalMinutes = 15;
    public const float DefaultVolume = 0.85f;
    public const int DefaultRepeatCount = 2;

    public static int ClampInterval(int minutes) =>
        Math.Clamp(minutes, MinIntervalMinutes, MaxIntervalMinutes);

    public static float ClampVolume(float volume) =>
        Math.Clamp(volume, 0.05f, 1.0f);

    public static int ClampRepeatCount(int count) =>
        Math.Clamp(count, 1, 10);

    public static long ComputeNextUtcMs(int intervalMinutes, DateTimeOffset? fromUtc = null)
    {
        var baseTime = fromUtc ?? DateTimeOffset.UtcNow;
        return baseTime.AddMinutes(ClampInterval(intervalMinutes)).ToUnixTimeMilliseconds();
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

    public static float GetVolume(Context? context = null) =>        ClampVolume(GetPrefs(context).GetFloat(KeyVolume, DefaultVolume));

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

    public static ActiveWindow GetActiveWindow(Context? context = null)
    {
        var prefs = GetPrefs(context);
        return new ActiveWindow(
            prefs.GetBoolean(KeyWindowEnabled, false),
            prefs.GetInt(KeyWindowStart, DefaultWindowStart),
            prefs.GetInt(KeyWindowEnd, DefaultWindowEnd));
    }

    public static void SetActiveWindow(ActiveWindow window, Context? context = null)
    {
        GetPrefs(context).Edit()!
            .PutBoolean(KeyWindowEnabled, window.Enabled)!
            .PutInt(KeyWindowStart, window.StartMinute)!
            .PutInt(KeyWindowEnd, window.EndMinute)!
            .Apply();
    }

    /// <summary>Next alarm time, honouring the saved active window.</summary>
    public static long ComputeNextWindowedUtcMs(int intervalMinutes, Context? context = null) =>
        GetActiveWindow(context)
            .NextAlarm(DateTimeOffset.UtcNow, ClampInterval(intervalMinutes), TimeZoneInfo.Local)
            .ToUnixTimeMilliseconds();

    public static void NotifyStateChanged(Context? context = null)
    {
        var ctx = context ?? Android.App.Application.Context;
        var intent = new Intent(ActionStateChanged);
        intent.SetPackage(ctx.PackageName);
        ctx.SendBroadcast(intent);
    }
#endif
}
