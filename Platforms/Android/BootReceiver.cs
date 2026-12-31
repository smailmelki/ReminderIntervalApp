using Android.App;
using Android.Content;
using ReminderIntervalApp.Services;

namespace ReminderIntervalApp.Platforms.Android;

[BroadcastReceiver(Name = "com.melki.reminderinterval.BootReceiver", Enabled = true, Exported = true)]
[IntentFilter(new[] { Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced })]
public class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        if (!ReminderSettingsStore.GetIsActive(context))
            return;

        var nowUtc = DateTimeOffset.UtcNow;
        long nowUtcMs = nowUtc.ToUnixTimeMilliseconds();
        long nextUtcMs = ReminderSettingsStore.GetNextAlarmUtcMs(context);
        bool windowEnabled = ReminderSettingsStore.GetActiveWindowEnabled(context);
        int startMinutes = ReminderSettingsStore.GetActiveWindowStartMinutes(context);
        int endMinutes = ReminderSettingsStore.GetActiveWindowEndMinutes(context);

        bool nextOutsideWindow = !ReminderSettingsStore.IsWithinActiveWindowAtUtc(
            nextUtcMs, windowEnabled, startMinutes, endMinutes, TimeZoneInfo.Local);

        if (nextUtcMs <= nowUtcMs || nextOutsideWindow)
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
