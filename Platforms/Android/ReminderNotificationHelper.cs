using Android.App;
using Android.Content;
using Android.OS;

namespace ReminderIntervalApp.Platforms.Android;

internal static class ReminderNotificationHelper
{
    public const string ChannelId = "reminder_playback_channel_v2";
    public const string ChannelName = "تنبيهات التذكير الصوتي";
    public const int PlaybackNotificationId = 4101;

    public static void EnsureChannel(Context context)
    {
        if (Build.VERSION.SdkInt < BuildVersionCodes.O)
            return;

        var nm = (NotificationManager?)context.GetSystemService(Context.NotificationService);
        if (nm is null)
            return;

        if (nm.GetNotificationChannel(ChannelId) is not null)
            return;

        var channel = new NotificationChannel(ChannelId, ChannelName, NotificationImportance.High)
        {
            Description = "إشعارات تشغيل صوت التذكير الدوري"
        };
        // Silence the channel itself because ReminderAudioService plays the chosen sound via MediaPlayer
        channel.SetSound(null, null);
        channel.EnableVibration(true);
        nm.CreateNotificationChannel(channel);
    }
}
