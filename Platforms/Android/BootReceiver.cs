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

        int minutes = ReminderSettingsStore.GetIntervalMinutes(context);
        long nowUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long nextUtcMs = ReminderSettingsStore.GetNextAlarmUtcMs(context);

        var window = ReminderSettingsStore.GetActiveWindow(context);

        if (nextUtcMs <= nowUtcMs ||
            !window.Contains(DateTimeOffset.FromUnixTimeMilliseconds(nextUtcMs).ToLocalTime().DateTime))
        {
            nextUtcMs = ReminderSettingsStore.ComputeNextWindowedUtcMs(minutes, context);
            ReminderSettingsStore.SetNextAlarmUtcMs(nextUtcMs, context);
        }

        ReminderAlarm.Schedule(context, nextUtcMs);
        ReminderSettingsStore.NotifyStateChanged(context);
    }
}
