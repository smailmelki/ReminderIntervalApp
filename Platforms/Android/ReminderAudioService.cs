using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Media;
using Android.OS;
using AndroidX.Core.App;
using ReminderIntervalApp.Models;
using ReminderIntervalApp.Services;

namespace ReminderIntervalApp.Platforms.Android;

[Service(
    Name = "com.melki.reminderinterval.ReminderAudioService",
    Exported = false,
    ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public class ReminderAudioService : Service, AudioManager.IOnAudioFocusChangeListener
{
    public const string ActionPlayAlarm = "com.melki.reminderinterval.ACTION_PLAY_ALARM";
    public const string ActionStopAudio = "com.melki.reminderinterval.ACTION_STOP_AUDIO";
    public const string ActionStopReminder = "com.melki.reminderinterval.ACTION_STOP_REMINDER";

    public static volatile bool IsPlaying;

    private MediaPlayer? _player;
    private AssetFileDescriptor? _afd;
    private AudioManager? _audioManager;
    private AudioFocusRequestClass? _focusRequest;
    private Handler? _timeoutHandler;
    private Java.Lang.Runnable? _timeoutRunnable;
    private int _remainingRepeats;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        ReminderNotificationHelper.EnsureChannel(this);
        var notification = BuildNotification();

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
            StartForeground(ReminderNotificationHelper.PlaybackNotificationId, notification, ForegroundService.TypeMediaPlayback);
        else
            StartForeground(ReminderNotificationHelper.PlaybackNotificationId, notification);

        var action = intent?.Action ?? ActionPlayAlarm;

        if (action == ActionStopReminder)
        {
            ReminderAlarm.Cancel(this);
            ReminderSettingsStore.SetIsActive(false, this);
            ReminderSettingsStore.ClearNextAlarmUtcMs(this);
            StopPlaybackAndSelf();
            return StartCommandResult.NotSticky;
        }

        if (action == ActionStopAudio)
        {
            StopPlaybackAndSelf();
            return StartCommandResult.NotSticky;
        }

        StartAlarmPlayback();
        return StartCommandResult.NotSticky;
    }

    private Notification BuildNotification()
    {
        int intervalMinutes = ReminderSettingsStore.GetIntervalMinutes(this);
        bool windowEnabled = ReminderSettingsStore.GetActiveWindowEnabled(this);
        int startMinutes = ReminderSettingsStore.GetActiveWindowStartMinutes(this);
        int endMinutes = ReminderSettingsStore.GetActiveWindowEndMinutes(this);

        string contentText = $"تنبيه كل {FormatIntervalArabic(intervalMinutes)}";
        if (windowEnabled && !ReminderSettingsStore.IsFullDayWindow(startMinutes, endMinutes))
        {
            contentText += $" ({FormatTimeOfDayArabic(startMinutes)} - {FormatTimeOfDayArabic(endMinutes)})";
        }

        var openIntent = new Intent(this, typeof(MainActivity));
        openIntent.AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var contentPi = PendingIntent.GetActivity(
            this, 100, openIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var stopAudioIntent = new Intent(this, typeof(ReminderAudioService));
        stopAudioIntent.SetAction(ActionStopAudio);
        var stopAudioPi = PendingIntent.GetService(
            this, 101, stopAudioIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var stopReminderIntent = new Intent(this, typeof(ReminderAudioService));
        stopReminderIntent.SetAction(ActionStopReminder);
        var stopReminderPi = PendingIntent.GetService(
            this, 102, stopReminderIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var builder = new NotificationCompat.Builder(this, ReminderNotificationHelper.ChannelId);
        builder.SetSmallIcon(global::Android.Resource.Drawable.IcLockIdleAlarm);
        builder.SetContentTitle("حان وقت التذكير");
        builder.SetContentText(contentText);
        builder.SetPriority(NotificationCompat.PriorityHigh);
        builder.SetCategory(NotificationCompat.CategoryAlarm);
        builder.SetOngoing(true);
        builder.SetAutoCancel(false);
        builder.SetContentIntent(contentPi);
        builder.AddAction(0, "إيقاف الصوت", stopAudioPi);
        builder.AddAction(0, "إيقاف التذكير", stopReminderPi);
        return builder.Build()!;
    }

    private static string FormatIntervalArabic(int minutes)
    {
        if (minutes == 1) return "دقيقة";
        if (minutes == 2) return "دقيقتين";
        if (minutes < 60) return $"{minutes} دقيقة";
        int h = minutes / 60;
        int m = minutes % 60;
        if (m == 0) return h == 1 ? "ساعة" : h == 2 ? "ساعتين" : $"{h} ساعات";
        return $"{h} س و {m} د";
    }

    private static string FormatTimeOfDayArabic(int minutesOfDay)
    {
        var time = DateTime.Today.AddMinutes(ReminderSettingsStore.ClampMinuteOfDay(minutesOfDay));
        string suffix = time.Hour < 12 ? "ص" : "م";
        int hour12 = time.Hour % 12;
        if (hour12 == 0) hour12 = 12;
        return $"{hour12:00}:{time.Minute:00} {suffix}";
    }

    private void StartAlarmPlayback()
    {
        ReleasePlayer();

        _remainingRepeats = ReminderSettingsStore.GetRepeatCount(this);
        float volume = ReminderSettingsStore.GetVolume(this);
        string soundId = ReminderSettingsStore.GetSelectedSoundId(this);
        string customPath = ReminderSettingsStore.GetCustomSoundPath(this);

        RequestAudioFocus();

        if (!TryPreparePlayer(soundId, customPath, volume))
        {
            // Fallback to default built-in chime if selected/custom sound failed
            if (!TryPreparePlayer(SoundCatalog.DefaultSoundId, string.Empty, volume))
            {
                StopPlaybackAndSelf();
                return;
            }
        }

        IsPlaying = true;
        ReminderSettingsStore.NotifyStateChanged(this);

        // Safety cap (60 seconds) in case a long custom audio file is selected
        _timeoutHandler = new Handler(Looper.MainLooper!);
        _timeoutRunnable = new Java.Lang.Runnable(StopPlaybackAndSelf);
        _timeoutHandler.PostDelayed(_timeoutRunnable, 60_000);

        _player?.Start();
    }

    private bool TryPreparePlayer(string soundId, string customPath, float volume)
    {
        try
        {
            var player = new MediaPlayer();
            var attrs = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Alarm)!
                .SetContentType(AudioContentType.Sonification)!
                .Build()!;
            player.SetAudioAttributes(attrs);

            var option = SoundCatalog.FindById(soundId);

            if (option.IsCustom && !string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            {
                player.SetDataSource(customPath);
            }
            else if (option.IsSystemDefault)
            {
                var uri = RingtoneManager.GetDefaultUri(RingtoneType.Notification)
                          ?? RingtoneManager.GetDefaultUri(RingtoneType.Alarm);
                if (uri is null)
                {
                    player.Release();
                    return false;
                }
                player.SetDataSource(this, uri);
            }
            else
            {
                string assetName = option.AssetFileName ?? "chime_default.wav";
                _afd = Assets!.OpenFd(assetName);
                player.SetDataSource(_afd.FileDescriptor, _afd.StartOffset, _afd.Length);
            }

            player.Prepare();
            player.SetVolume(volume, volume);

            player.Completion += (_, _) =>
            {
                _remainingRepeats--;
                if (_remainingRepeats > 0 && _player is not null)
                {
                    try
                    {
                        _player.SeekTo(0);
                        _player.Start();
                        return;
                    }
                    catch
                    {
                        // Ignore and finish cleanly
                    }
                }
                StopPlaybackAndSelf();
            };

            player.Error += (_, _) =>
            {
                StopPlaybackAndSelf();
            };

            _player = player;
            return true;
        }
        catch
        {
            ReleasePlayer();
            return false;
        }
    }

    private void RequestAudioFocus()
    {
        _audioManager ??= (AudioManager?)GetSystemService(AudioService);
        if (_audioManager is null)
            return;

        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            var attrs = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Alarm)!
                .SetContentType(AudioContentType.Sonification)!
                .Build()!;

            _focusRequest = new AudioFocusRequestClass.Builder(AudioFocus.GainTransientMayDuck)
                .SetAudioAttributes(attrs)!
                .SetOnAudioFocusChangeListener(this)!
                .Build();

            if (_focusRequest is not null)
                _audioManager.RequestAudioFocus(_focusRequest);
        }
        else
        {
#pragma warning disable CA1422
            _audioManager.RequestAudioFocus(this, global::Android.Media.Stream.Alarm, AudioFocus.GainTransientMayDuck);
#pragma warning restore CA1422
        }
    }

    private void AbandonAudioFocus()
    {
        if (_audioManager is null)
            return;

        if (Build.VERSION.SdkInt >= BuildVersionCodes.O && _focusRequest is not null)
        {
            _audioManager.AbandonAudioFocusRequest(_focusRequest);
            _focusRequest = null;
        }
        else
        {
#pragma warning disable CA1422
            _audioManager.AbandonAudioFocus(this);
#pragma warning restore CA1422
        }
    }

    public void OnAudioFocusChange(AudioFocus focusChange)
    {
        if (focusChange == AudioFocus.Loss)
        {
            StopPlaybackAndSelf();
        }
    }

    private void ReleasePlayer()
    {
        if (_timeoutHandler is not null && _timeoutRunnable is not null)
        {
            _timeoutHandler.RemoveCallbacks(_timeoutRunnable);
            _timeoutRunnable = null;
            _timeoutHandler = null;
        }

        if (_player is not null)
        {
            try
            {
                if (_player.IsPlaying)
                    _player.Stop();
            }
            catch { }

            _player.Release();
            _player.Dispose();
            _player = null;
        }

        if (_afd is not null)
        {
            try { _afd.Close(); } catch { }
            _afd.Dispose();
            _afd = null;
        }
    }

    private void StopPlaybackAndSelf()
    {
        ReleasePlayer();
        AbandonAudioFocus();

        if (IsPlaying)
        {
            IsPlaying = false;
            ReminderSettingsStore.NotifyStateChanged(this);
        }

        if (Build.VERSION.SdkInt >= BuildVersionCodes.N)
            StopForeground(StopForegroundFlags.Remove);
        else
        {
#pragma warning disable CA1422
            StopForeground(true);
#pragma warning restore CA1422
        }

        StopSelf();
    }

    public override void OnDestroy()
    {
        ReleasePlayer();
        AbandonAudioFocus();
        IsPlaying = false;
        base.OnDestroy();
    }
}
