using Android.App;
using Android.Content;
using Android.OS;

namespace ReminderIntervalApp.Platforms.Android;

internal static class ReminderAlarm
{
    private const int RequestCode = 7731;

    public static bool CanScheduleExactAlarms(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
            return true;

        var am = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        return am?.CanScheduleExactAlarms() == true;
    }

    public static bool Schedule(Context context, long triggerAtUtcMs)
    {
        var am = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        if (am is null)
            return false;

        var intent = new Intent(context, typeof(AlarmReceiver));
        var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;
        var pi = PendingIntent.GetBroadcast(context, RequestCode, intent, flags);
        if (pi is null)
            return false;

        bool canExact = CanScheduleExactAlarms(context);

        if (canExact)
        {
            try
            {
                if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
                    am.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtUtcMs, pi);
                else
                    am.SetExact(AlarmType.RtcWakeup, triggerAtUtcMs, pi);

                return true;
            }
            catch (Java.Lang.SecurityException)
            {
                // Permission was revoked concurrently; fall back to inexact alarm
            }
        }

        if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            am.SetAndAllowWhileIdle(AlarmType.RtcWakeup, triggerAtUtcMs, pi);
        else
            am.Set(AlarmType.RtcWakeup, triggerAtUtcMs, pi);

        return false;
    }

    public static void Cancel(Context context)
    {
        var am = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        var intent = new Intent(context, typeof(AlarmReceiver));
        var flags = PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable;
        var pi = PendingIntent.GetBroadcast(context, RequestCode, intent, flags);
        if (pi is not null)
        {
            am?.Cancel(pi);
            pi.Cancel();
        }
    }
}
