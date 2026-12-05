using Android.App;
using Android.Content;
using Android.OS;
using AndroidX.Core.Content;
using ReminderIntervalApp.Services;

namespace ReminderIntervalApp.Platforms.Android;

[BroadcastReceiver(Name = "com.melki.reminderinterval.AlarmReceiver", Enabled = true, Exported = false)]
public class AlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
            return;

        if (!ReminderSettingsStore.GetIsActive(context))
            return;

        PowerManager.WakeLock? wakeLock = null;
        try
        {
            var pm = (PowerManager?)context.GetSystemService(Context.PowerService);
            wakeLock = pm?.NewWakeLock(WakeLockFlags.Partial, "com.melki.reminderinterval:AlarmWakeLock");
            wakeLock?.Acquire(10_000);

            int intervalMinutes = ReminderSettingsStore.GetIntervalMinutes(context);
            long nextUtcMs = ReminderSettingsStore.ComputeNextUtcMs(intervalMinutes);
            ReminderSettingsStore.SetNextAlarmUtcMs(nextUtcMs, context);
            ReminderAlarm.Schedule(context, nextUtcMs);
            ReminderSettingsStore.NotifyStateChanged(context);

            var serviceIntent = new Intent(context, typeof(ReminderAudioService));
            serviceIntent.SetAction(ReminderAudioService.ActionPlayAlarm);
            ContextCompat.StartForegroundService(context, serviceIntent);
        }
        finally
        {
            if (wakeLock?.IsHeld == true)
                wakeLock.Release();
        }
    }
}
