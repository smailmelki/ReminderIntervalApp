#if ANDROID
using Android.Content;
using Android.Content.Res;
using Android.Media;
using Android.OS;
using Android.Provider;
using AndroidX.Core.Content;
using ReminderIntervalApp.Models;
using ReminderIntervalApp.Platforms.Android;
#endif

namespace ReminderIntervalApp.Services;

public sealed class ReminderService : IDisposable
{
    public event Action? StateChanged;
    public event Action? PreviewEnded;

#if ANDROID
    private MediaPlayer? _previewPlayer;
    private AssetFileDescriptor? _previewAfd;
    private StateBroadcastReceiver? _stateReceiver;
#endif

    public ReminderService()
    {
#if ANDROID
        var ctx = Android.App.Application.Context;
        _stateReceiver = new StateBroadcastReceiver(() => StateChanged?.Invoke());
        var filter = new IntentFilter(ReminderSettingsStore.ActionStateChanged);
        ContextCompat.RegisterReceiver(ctx, _stateReceiver, filter, ContextCompat.ReceiverNotExported);
#endif
    }

    public bool HasNotificationPermission()
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return true;

        var ctx = Android.App.Application.Context;
        return ContextCompat.CheckSelfPermission(ctx, Android.Manifest.Permission.PostNotifications)
               == Android.Content.PM.Permission.Granted;
#else
        return true;
#endif
    }

    public async Task<bool> RequestNotificationPermissionAsync()
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return true;

        var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
        if (status == PermissionStatus.Granted)
            return true;

        status = await Permissions.RequestAsync<Permissions.PostNotifications>();
        return status == PermissionStatus.Granted;
#else
        return await Task.FromResult(true);
#endif
    }

    public bool CanScheduleExactAlarms()
    {
#if ANDROID
        return ReminderAlarm.CanScheduleExactAlarms(Android.App.Application.Context);
#else
        return true;
#endif
    }

    public bool IsIgnoringBatteryOptimizations()
    {
#if ANDROID
        if (Build.VERSION.SdkInt < BuildVersionCodes.M)
            return true;

        var ctx = Android.App.Application.Context;
        var pm = (PowerManager?)ctx.GetSystemService(Context.PowerService);
        return pm?.IsIgnoringBatteryOptimizations(ctx.PackageName) == true;
#else
        return true;
#endif
    }

    public void OpenExactAlarmSettings()
    {
#if ANDROID
        if (!OperatingSystem.IsAndroidVersionAtLeast(31))
            return;

        var ctx = Android.App.Application.Context;
        var intent = new Intent(Settings.ActionRequestScheduleExactAlarm);
        intent.SetData(Android.Net.Uri.Parse("package:" + ctx.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        ctx.StartActivity(intent);
#endif
    }

    public void OpenNotificationSettings()
    {
#if ANDROID
        var ctx = Android.App.Application.Context;
        Intent intent;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            intent = new Intent(Settings.ActionAppNotificationSettings);
            intent.PutExtra(Settings.ExtraAppPackage, ctx.PackageName);
        }
        else
        {
            intent = new Intent(Settings.ActionApplicationDetailsSettings);
            intent.SetData(Android.Net.Uri.Parse("package:" + ctx.PackageName));
        }
        intent.AddFlags(ActivityFlags.NewTask);
        ctx.StartActivity(intent);
#endif
    }

    public void OpenBatteryOptimizationSettings()
    {
#if ANDROID
        var ctx = Android.App.Application.Context;
        try
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.M)
            {
                var intent = new Intent(Settings.ActionIgnoreBatteryOptimizationSettings);
                intent.AddFlags(ActivityFlags.NewTask);
                ctx.StartActivity(intent);
                return;
            }
        }
        catch
        {
            // Fall through to app details
        }

        var fallback = new Intent(Settings.ActionApplicationDetailsSettings);
        fallback.SetData(Android.Net.Uri.Parse("package:" + ctx.PackageName));
        fallback.AddFlags(ActivityFlags.NewTask);
        ctx.StartActivity(fallback);
#endif
    }

    public (bool ScheduledExact, long NextUtcMs) StartReminder(int intervalMinutes)
    {
        int clamped = ReminderSettingsStore.ClampInterval(intervalMinutes);

#if ANDROID
        var ctx = Android.App.Application.Context;
        ReminderNotificationHelper.EnsureChannel(ctx);
        ReminderSettingsStore.SetIntervalMinutes(clamped, ctx);
        long nextUtcMs = ReminderSettingsStore.ComputeNextUtcMsFromSettings(
            ctx,
            alignStartIfCurrentlyOutside: true);
        ReminderSettingsStore.SetIsActive(true, ctx);
        ReminderSettingsStore.SetNextAlarmUtcMs(nextUtcMs, ctx);
        bool exact = ReminderAlarm.Schedule(ctx, nextUtcMs);
        return (exact, nextUtcMs);
#else
        long nextUtcMs = ReminderSettingsStore.ComputeNextUtcMs(clamped);
        return (true, nextUtcMs);
#endif
    }

    public (bool ScheduledExact, long NextUtcMs) RescheduleActiveReminder()
    {
#if ANDROID
        var ctx = Android.App.Application.Context;
        if (!ReminderSettingsStore.GetIsActive(ctx))
            return (true, 0L);

        long nextUtcMs = ReminderSettingsStore.ComputeNextUtcMsFromSettings(
            ctx,
            alignStartIfCurrentlyOutside: true);
        ReminderSettingsStore.SetNextAlarmUtcMs(nextUtcMs, ctx);
        bool exact = ReminderAlarm.Schedule(ctx, nextUtcMs);
        ReminderSettingsStore.NotifyStateChanged(ctx);
        return (exact, nextUtcMs);
#else
        return (true, 0L);
#endif
    }

    public void StopReminder()
    {
        StopPreview();

#if ANDROID
        var ctx = Android.App.Application.Context;
        ReminderAlarm.Cancel(ctx);
        ReminderSettingsStore.SetIsActive(false, ctx);
        ReminderSettingsStore.ClearNextAlarmUtcMs(ctx);

        if (ReminderAudioService.IsPlaying)
        {
            var intent = new Intent(ctx, typeof(ReminderAudioService));
            intent.SetAction(ReminderAudioService.ActionStopAudio);
            ctx.StartService(intent);
        }
#endif
    }

    public void StopAlarmAudio()
    {
        StopPreview();

#if ANDROID
        if (!ReminderAudioService.IsPlaying)
            return;

        var ctx = Android.App.Application.Context;
        var intent = new Intent(ctx, typeof(ReminderAudioService));
        intent.SetAction(ReminderAudioService.ActionStopAudio);
        ctx.StartService(intent);
#endif
    }

    public bool IsAlarmAudioPlaying
    {
        get
        {
#if ANDROID
            return ReminderAudioService.IsPlaying;
#else
            return false;
#endif
        }
    }

    public bool IsPreviewPlaying
    {
        get
        {
#if ANDROID
            try { return _previewPlayer?.IsPlaying == true; }
            catch { return false; }
#else
            return false;
#endif
        }
    }

    public bool StartPreview(string soundId, string customPath, float volume)
    {
        StopPreview();

#if ANDROID
        var ctx = Android.App.Application.Context;
        try
        {
            var player = new MediaPlayer();
            var attrs = new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Alarm)!
                .SetContentType(AudioContentType.Sonification)!
                .Build()!;
            player.SetAudioAttributes(attrs);

            var option = Models.SoundCatalog.FindById(soundId);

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
                player.SetDataSource(ctx, uri);
            }
            else
            {
                string assetName = option.AssetFileName ?? "chime_default.wav";
                _previewAfd = ctx.Assets!.OpenFd(assetName);
                player.SetDataSource(_previewAfd.FileDescriptor, _previewAfd.StartOffset, _previewAfd.Length);
            }

            player.Prepare();
            float clampedVol = ReminderSettingsStore.ClampVolume(volume);
            player.SetVolume(clampedVol, clampedVol);

            player.Completion += (_, _) =>
            {
                StopPreview();
                PreviewEnded?.Invoke();
            };
            player.Error += (_, _) =>
            {
                StopPreview();
                PreviewEnded?.Invoke();
            };

            _previewPlayer = player;
            _previewPlayer.Start();
            return true;
        }
        catch
        {
            StopPreview();
            return false;
        }
#else
        return false;
#endif
    }

    public void StopPreview()
    {
#if ANDROID
        if (_previewPlayer is not null)
        {
            try
            {
                if (_previewPlayer.IsPlaying)
                    _previewPlayer.Stop();
            }
            catch { }

            _previewPlayer.Release();
            _previewPlayer.Dispose();
            _previewPlayer = null;
        }

        if (_previewAfd is not null)
        {
            try { _previewAfd.Close(); } catch { }
            _previewAfd.Dispose();
            _previewAfd = null;
        }
#endif
    }

    public async Task<(bool Success, string? SavedPath, string? ErrorMessage)> ImportCustomSoundAsync(FileResult file)
    {
#if ANDROID
        string? temporaryPath = null;
        string? newPath = null;
        bool settingsUpdated = false;

        try
        {
            string ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(ext) || !ext.Skip(1).All(char.IsLetterOrDigit))
                ext = ".mp3";

            string destDir = FileSystem.AppDataDirectory;
            Directory.CreateDirectory(destDir);

            // Import to a unique temporary file while keeping the current sound intact.
            string fileId = Guid.NewGuid().ToString("N");
            temporaryPath = Path.Combine(destDir, $"import_{fileId}{ext}");
            newPath = Path.Combine(destDir, $"custom_reminder_sound_{fileId}{ext}");

            await using (var src = await file.OpenReadAsync())
            await using (var dst = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await src.CopyToAsync(dst);
                await dst.FlushAsync();
            }

            var fileInfo = new FileInfo(temporaryPath);
            if (!fileInfo.Exists || fileInfo.Length == 0)
                throw new InvalidDataException("الملف الصوتي فارغ أو غير صالح.");

            // Validate the imported audio before changing the saved settings.
            using (var testPlayer = new MediaPlayer())
            {
                testPlayer.SetDataSource(temporaryPath);
                testPlayer.Prepare();

                if (testPlayer.Duration <= 0)
                    throw new InvalidDataException("تعذر تحديد مدة الملف الصوتي.");
            }

            // Promote the validated file, then atomically switch the stored selection.
            File.Move(temporaryPath, newPath);
            temporaryPath = null;

            ReminderSettingsStore.SetCustomSound(newPath, file.FileName);
            settingsUpdated = true;

            // Remove previous imports only after the new path has been saved.
            foreach (var oldFile in Directory.GetFiles(destDir, "custom_reminder_sound*"))
            {
                if (string.Equals(oldFile, newPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                try { File.Delete(oldFile); }
                catch
                {
                    // Cleanup failure must not undo a successful import.
                }
            }

            return (true, newPath, null);
        }
        catch (Exception ex)
        {
            // On failure, leave the previously selected sound untouched.
            if (!settingsUpdated && !string.IsNullOrWhiteSpace(newPath))
            {
                try
                {
                    if (File.Exists(newPath))
                        File.Delete(newPath);
                }
                catch { }
            }

            if (!string.IsNullOrWhiteSpace(temporaryPath))
            {
                try
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch { }
            }

            return (false, null, $"تعذر استيراد الملف الصوتي: {ex.Message}");
        }
#else
        return await Task.FromResult((false, (string?)null, "غير مدعوم على هذه المنصة."));
#endif
    }

    public void Dispose()
    {
        StopPreview();
#if ANDROID
        if (_stateReceiver is not null)
        {
            try
            {
                Android.App.Application.Context.UnregisterReceiver(_stateReceiver);
            }
            catch { }
            _stateReceiver.Dispose();
            _stateReceiver = null;
        }
#endif
    }

#if ANDROID
    private sealed class StateBroadcastReceiver(Action onReceive) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            onReceive();
        }
    }
#endif
}
