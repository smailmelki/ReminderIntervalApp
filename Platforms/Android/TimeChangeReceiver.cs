using Android.App;
using Android.Content;
using ReminderIntervalApp.Services;

namespace ReminderIntervalApp.Platforms.Android;

[BroadcastReceiver(Name = "com.melki.reminderinterval.TimeChangeReceiver", Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionTimeChanged, Intent.ActionTimezoneChanged })]
public class TimeChangeReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        if (!ReminderSettingsStore.GetIsActive(context))
            return;

        int minutes = ReminderSettingsStore.GetIntervalMinutes(context);
        bool windowEnabled = ReminderSettingsStore.GetActiveWindowEnabled(context);
        int startMinutes = ReminderSettingsStore.GetActiveWindowStartMinutes(context);
        int endMinutes = ReminderSettingsStore.GetActiveWindowEndMinutes(context);
        var nowUtc = DateTimeOffset.UtcNow;
        long nowUtcMs = nowUtc.ToUnixTimeMilliseconds();
        long nextUtcMs = ReminderSettingsStore.GetNextAlarmUtcMs(context);
        bool timezoneChanged = intent?.Action == Intent.ActionTimezoneChanged;

        bool hasActiveWindow = windowEnabled && !ReminderSettingsStore.IsFullDayWindow(startMinutes, endMinutes);
        long maxAllowedUtcMs = hasActiveWindow
            ? nowUtcMs + (ReminderSettingsStore.MinutesPerDay + minutes + 1L) * 60_000L
            : nowUtcMs + (minutes + 1L) * 60_000L;

        bool nextOutsideWindow = !ReminderSettingsStore.IsWithinActiveWindowAtUtc(
            nextUtcMs, windowEnabled, startMinutes, endMinutes, TimeZoneInfo.Local);

        // If timezone changed, clock jumped past/far from the scheduled time, or alarm falls outside active window, reschedule cleanly
        if (timezoneChanged || nextUtcMs <= nowUtcMs || nextUtcMs > maxAllowedUtcMs || nextOutsideWindow)
        {
            nextUtcMs = ReminderSettingsStore.ComputeNextUtcMsFromSettings(
                context,
                fromUtc: nowUtc,
                alignStartIfCurrentlyOutside: true);
            ReminderSettingsStore.SetNextAlarmUtcMs(nextUtcMs, context);
        }

        ReminderAlarm.Schedule(context, nextUtcMs);
        ReminderSettingsStore.NotifyStateChanged(context);
    }
}
