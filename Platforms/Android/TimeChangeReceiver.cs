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

        TimeZoneInfo.ClearCachedData();

        int minutes = ReminderSettingsStore.GetIntervalMinutes(context);
        long nowUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long nextUtcMs = ReminderSettingsStore.GetNextAlarmUtcMs(context);
        long expectedUtcMs = ReminderSettingsStore.ComputeNextWindowedUtcMs(minutes, context);
        var window = ReminderSettingsStore.GetActiveWindow(context);

        // If system clock jumped past the scheduled time or too far into the future, reschedule cleanly
        if (nextUtcMs <= nowUtcMs || nextUtcMs > expectedUtcMs + 60_000L ||
            !window.Contains(DateTimeOffset.FromUnixTimeMilliseconds(nextUtcMs).ToLocalTime().DateTime))
        {
            nextUtcMs = expectedUtcMs;
            ReminderSettingsStore.SetNextAlarmUtcMs(nextUtcMs, context);
        }

        ReminderAlarm.Schedule(context, nextUtcMs);
        ReminderSettingsStore.NotifyStateChanged(context);
    }
}
