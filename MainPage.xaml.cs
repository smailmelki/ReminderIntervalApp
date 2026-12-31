using ReminderIntervalApp.Models;
using ReminderIntervalApp.Services;

namespace ReminderIntervalApp;

public partial class MainPage : ContentPage
{
    private readonly ReminderService _service;
    private readonly AppUpdateService _updateService;
    private readonly IReadOnlyList<SoundOption> _soundOptions = SoundCatalog.All;

    private int _minutes = ReminderSettingsStore.DefaultIntervalMinutes;
    private int _repeatCount = ReminderSettingsStore.DefaultRepeatCount;
    private float _volume = ReminderSettingsStore.DefaultVolume;
    private string _selectedSoundId = SoundCatalog.DefaultSoundId;
    private bool _activeWindowEnabled = ReminderSettingsStore.DefaultActiveWindowEnabled;
    private int _windowStartMinutes = ReminderSettingsStore.DefaultActiveWindowStartMinutes;
    private int _windowEndMinutes = ReminderSettingsStore.DefaultActiveWindowEndMinutes;
    private long _nextAlarmUtcMs;
    private bool _isInitializing = true;
    private string? _pendingUpdateApkUrl;
    private IDispatcherTimer? _uiTimer;

    public MainPage(ReminderService service, AppUpdateService updateService)
    {
        InitializeComponent();
        _service = service;
        _updateService = updateService;

        _service.StateChanged += OnServiceStateChanged;
        _service.PreviewEnded += OnPreviewEnded;

        CurrentVersionLabel.Text = $"الإصدار الحالي: {_updateService.CurrentVersion}";
        SoundPicker.ItemsSource = _soundOptions.Select(s => s.DisplayName).ToList();
        LoadFromSettings();
        _isInitializing = false;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        LoadFromSettings();
        RefreshPermissionStatuses();

    }

    private void OnServiceStateChanged()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            LoadFromSettings();
            RefreshPermissionStatuses();
        });
    }

    private void OnPreviewEnded()
    {
        MainThread.BeginInvokeOnMainThread(UpdateAudioButtons);
    }

    private void LoadFromSettings()
    {
        _isInitializing = true;

#if ANDROID
        bool isActive = ReminderSettingsStore.GetIsActive();
        _minutes = ReminderSettingsStore.GetIntervalMinutes();
        _nextAlarmUtcMs = ReminderSettingsStore.GetNextAlarmUtcMs();
        _selectedSoundId = ReminderSettingsStore.GetSelectedSoundId();
        _volume = ReminderSettingsStore.GetVolume();
        _repeatCount = ReminderSettingsStore.GetRepeatCount();
        _activeWindowEnabled = ReminderSettingsStore.GetActiveWindowEnabled();
        _windowStartMinutes = ReminderSettingsStore.GetActiveWindowStartMinutes();
        _windowEndMinutes = ReminderSettingsStore.GetActiveWindowEndMinutes();
        string customName = ReminderSettingsStore.GetCustomSoundName();
        string customPath = ReminderSettingsStore.GetCustomSoundPath();
#else
        bool isActive = false;
        string customName = string.Empty;
        string customPath = string.Empty;
#endif

        UpdateIntervalDisplay();
        UpdatePresetHighlights();
        UpdateActiveWindowUi();

        int soundIndex = 0;
        for (int i = 0; i < _soundOptions.Count; i++)
        {
            if (_soundOptions[i].Id == _selectedSoundId)
            {
                soundIndex = i;
                break;
            }
        }
        SoundPicker.SelectedIndex = soundIndex;

        if (!string.IsNullOrWhiteSpace(customName) && !string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            CustomSoundLabel.Text = $"الملف المخصص: {customName}";
        else
            CustomSoundLabel.Text = "لا يوجد ملف مخصص مختار حالياً";

        VolumeSlider.Value = _volume;
        VolumeValueLabel.Text = $"{Math.Round(_volume * 100)}%";
        RepeatCountLabel.Text = _repeatCount.ToString();

        UpdateActiveStateUi(isActive);
        UpdateAudioButtons();

        _isInitializing = false;
    }

    private void UpdateActiveStateUi(bool isActive)
    {
        if (isActive)
        {
            UpdateRunningStatusBadge();
            StartButton.Text = "✓ التذكير نشط";
            StartButton.BackgroundColor = Color.FromArgb("#15803D");

            if (_nextAlarmUtcMs > 0)
            {
                NextTimeLabel.Text = FormatNextAlarmLabel(_nextAlarmUtcMs);
            }
            else
            {
                NextTimeLabel.Text = "التنبيه التالي: مجدول";
            }

            StartUiCountdownTimer();
            UpdateCountdownLabel();
        }
        else
        {
            _uiTimer?.Stop();
            StatusBadge.BackgroundColor = Color.FromArgb("#E2E8F0");
            StatusLabel.Text = "متوقف";
            StatusLabel.TextColor = Color.FromArgb("#334155");
            StartButton.Text = "▶ بدء التذكير";
            StartButton.BackgroundColor = Color.FromArgb("#1D4ED8");
            CountdownLabel.Text = "--:--";
            NextTimeLabel.Text = "التنبيه التالي: غير مجدول";
        }
    }

    private void UpdateRunningStatusBadge()
    {
        bool insideWindow = !_activeWindowEnabled ||
                            ReminderSettingsStore.IsFullDayWindow(_windowStartMinutes, _windowEndMinutes) ||
                            ReminderSettingsStore.IsWithinActiveWindow(
                                DateTimeOffset.Now.TimeOfDay,
                                _windowStartMinutes,
                                _windowEndMinutes);

        if (insideWindow)
        {
            StatusBadge.BackgroundColor = Color.FromArgb("#DCFCE7");
            StatusLabel.Text = "يعمل";
            StatusLabel.TextColor = Color.FromArgb("#15803D");
        }
        else
        {
            StatusBadge.BackgroundColor = Color.FromArgb("#FEF3C7");
            StatusLabel.Text = "في انتظار الفترة";
            StatusLabel.TextColor = Color.FromArgb("#B45309");
        }
    }

    private string FormatNextAlarmLabel(long nextUtcMs)
    {
        var nextLocal = DateTimeOffset.FromUnixTimeMilliseconds(nextUtcMs).ToLocalTime();
        var today = DateTimeOffset.Now.Date;
        string daySuffix = string.Empty;
        if (nextLocal.Date == today.AddDays(1))
            daySuffix = " (غداً)";
        else if (nextLocal.Date > today.AddDays(1))
            daySuffix = $" ({nextLocal:MM/dd})";

        bool insideWindow = !_activeWindowEnabled ||
                            ReminderSettingsStore.IsFullDayWindow(_windowStartMinutes, _windowEndMinutes) ||
                            ReminderSettingsStore.IsWithinActiveWindow(
                                DateTimeOffset.Now.TimeOfDay,
                                _windowStartMinutes,
                                _windowEndMinutes);

        string prefix = insideWindow ? "التنبيه التالي" : "سيستأنف التذكير";
        string timeText = FormatTimeOfDayArabic(nextLocal.Hour * 60 + nextLocal.Minute, nextLocal.Second);
        return $"{prefix}: {timeText}{daySuffix}";
    }

    private static string FormatTimeOfDayArabic(int minutesOfDay, int? seconds = null)
    {
        int clamped = ReminderSettingsStore.ClampMinuteOfDay(minutesOfDay);
        int hour24 = clamped / 60;
        int minute = clamped % 60;
        string suffix = hour24 < 12 ? "ص" : "م";
        int hour12 = hour24 % 12;
        if (hour12 == 0) hour12 = 12;

        if (seconds.HasValue)
            return $"{hour12:00}:{minute:00}:{seconds.Value:00} {suffix}";

        return $"{hour12:00}:{minute:00} {suffix}";
    }

    private void StartUiCountdownTimer()
    {
        if (_uiTimer is null)
        {
            _uiTimer = Dispatcher.CreateTimer();
            _uiTimer.Interval = TimeSpan.FromSeconds(1);
            _uiTimer.Tick += (_, _) => UpdateCountdownLabel();
        }

        if (!_uiTimer.IsRunning)
            _uiTimer.Start();
    }

    private void UpdateCountdownLabel()
    {
#if ANDROID
        long storedNext = ReminderSettingsStore.GetNextAlarmUtcMs();
        if (storedNext > 0)
            _nextAlarmUtcMs = storedNext;
#endif
        UpdateRunningStatusBadge();

        if (_nextAlarmUtcMs <= 0)
        {
            CountdownLabel.Text = "--:--";
            return;
        }

        var remaining = DateTimeOffset.FromUnixTimeMilliseconds(_nextAlarmUtcMs) - DateTimeOffset.UtcNow;
        if (remaining < TimeSpan.Zero)
            remaining = TimeSpan.Zero;

        if (remaining.TotalHours >= 1)
            CountdownLabel.Text = $"{(int)remaining.TotalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
        else
            CountdownLabel.Text = $"{remaining.Minutes:00}:{remaining.Seconds:00}";

        NextTimeLabel.Text = FormatNextAlarmLabel(_nextAlarmUtcMs);
    }

    private void UpdateIntervalDisplay()
    {
        SelectedIntervalLabel.Text = $"الفترة المختارة: {FormatArabicInterval(_minutes)}";
    }

    private static string FormatArabicInterval(int minutes)
    {
        if (minutes == 1) return "دقيقة واحدة";
        if (minutes == 2) return "دقيقتان";
        if (minutes <= 10) return $"{minutes} دقائق";
        if (minutes < 60) return $"{minutes} دقيقة";

        int h = minutes / 60;
        int m = minutes % 60;
        string hText = h == 1 ? "ساعة" : h == 2 ? "ساعتان" : h <= 10 ? $"{h} ساعات" : $"{h} ساعة";
        if (m == 0) return hText;

        string mText = m == 1 ? "دقيقة" : m == 2 ? "دقيقتين" : m <= 10 ? $"{m} دقائق" : $"{m} دقيقة";
        return $"{hText} و{mText}";
    }

    private void UpdatePresetHighlights()
    {
        var map = new (Button Btn, int Mins)[]
        {
            (Preset1Btn, 1),
            (Preset5Btn, 5),
            (Preset10Btn, 10),
            (Preset15Btn, 15),
            (Preset30Btn, 30),
            (Preset60Btn, 60)
        };

        foreach (var (btn, mins) in map)
        {
            bool selected = _minutes == mins;
            btn.BackgroundColor = selected ? Color.FromArgb("#1D4ED8") : Color.FromArgb("#F1F5F9");
            btn.TextColor = selected ? Colors.White : Color.FromArgb("#0F172A");
        }
    }

    private void UpdateActiveWindowUi()
    {
        ActiveWindowSwitch.IsToggled = _activeWindowEnabled;
        ActiveWindowControls.IsVisible = _activeWindowEnabled;
        StartTimePicker.Time = ReminderSettingsStore.FromMinuteOfDay(_windowStartMinutes);
        EndTimePicker.Time = ReminderSettingsStore.FromMinuteOfDay(_windowEndMinutes);

        string rangeText = $"من {FormatTimeOfDayArabic(_windowStartMinutes)} إلى {FormatTimeOfDayArabic(_windowEndMinutes)}";

        if (!_activeWindowEnabled)
        {
            ActiveWindowSummaryLabel.Text = "يعمل طوال اليوم (24 ساعة)";
            ActiveWindowSummaryLabel.TextColor = Color.FromArgb("#64748B");
            HeaderWindowLabel.IsVisible = false;
        }
        else if (ReminderSettingsStore.IsFullDayWindow(_windowStartMinutes, _windowEndMinutes))
        {
            ActiveWindowSummaryLabel.Text = "البداية تساوي النهاية — يعمل طوال اليوم";
            ActiveWindowSummaryLabel.TextColor = Color.FromArgb("#B45309");
            HeaderWindowLabel.Text = "فترة التفعيل: 24 ساعة (البداية تساوي النهاية)";
            HeaderWindowLabel.TextColor = Color.FromArgb("#B45309");
            HeaderWindowLabel.IsVisible = true;
            WindowHintBorder.BackgroundColor = Color.FromArgb("#FEF3C7");
            WindowHintLabel.TextColor = Color.FromArgb("#B45309");
            WindowHintLabel.Text = "وقت البداية يساوي النهاية، لذلك سيعمل التذكير طوال اليوم (24 ساعة).";
        }
        else if (ReminderSettingsStore.IsOvernightWindow(_windowStartMinutes, _windowEndMinutes))
        {
            ActiveWindowSummaryLabel.Text = $"{rangeText} (ليلي)";
            ActiveWindowSummaryLabel.TextColor = Color.FromArgb("#1D4ED8");
            HeaderWindowLabel.Text = $"أوقات العمل: {rangeText} (يعبر منتصف الليل)";
            HeaderWindowLabel.TextColor = Color.FromArgb("#475569");
            HeaderWindowLabel.IsVisible = true;
            WindowHintBorder.BackgroundColor = Color.FromArgb("#EFF6FF");
            WindowHintLabel.TextColor = Color.FromArgb("#1D4ED8");
            WindowHintLabel.Text = "فترة تعبر منتصف الليل: يعمل التذكير من وقت البداية حتى وقت النهاية في اليوم التالي، ويتوقف خارج ذلك.";
        }
        else
        {
            ActiveWindowSummaryLabel.Text = rangeText;
            ActiveWindowSummaryLabel.TextColor = Color.FromArgb("#1D4ED8");
            HeaderWindowLabel.Text = $"أوقات العمل: {rangeText}";
            HeaderWindowLabel.TextColor = Color.FromArgb("#475569");
            HeaderWindowLabel.IsVisible = true;
            WindowHintBorder.BackgroundColor = Color.FromArgb("#EFF6FF");
            WindowHintLabel.TextColor = Color.FromArgb("#1D4ED8");
            WindowHintLabel.Text = "سيتوقف التذكير تلقائياً خارج هذه الفترة (مثلاً في الليل)، ويُستأنف تلقائياً عند بداية الفترة في اليوم التالي.";
        }

        UpdateWindowPresetHighlights();
    }

    private void UpdateWindowPresetHighlights()
    {
        var presets = new (Button Btn, int Start, int End)[]
        {
            (WindowPresetDayBtn, 480, 1200),
            (WindowPresetWorkBtn, 540, 1020),
            (WindowPresetExtendedBtn, 480, 1320)
        };

        foreach (var (btn, start, end) in presets)
        {
            bool selected = _windowStartMinutes == start && _windowEndMinutes == end;
            btn.BackgroundColor = selected ? Color.FromArgb("#1D4ED8") : Color.FromArgb("#F1F5F9");
            btn.TextColor = selected ? Colors.White : Color.FromArgb("#0F172A");
        }
    }

    private void ApplyActiveWindowSettings(bool enabled, int startMinutes, int endMinutes)
    {
        _activeWindowEnabled = enabled;
        _windowStartMinutes = ReminderSettingsStore.ClampMinuteOfDay(startMinutes);
        _windowEndMinutes = ReminderSettingsStore.ClampMinuteOfDay(endMinutes);

#if ANDROID
        ReminderSettingsStore.SetActiveWindowEnabled(_activeWindowEnabled);
        ReminderSettingsStore.SetActiveWindowStartMinutes(_windowStartMinutes);
        ReminderSettingsStore.SetActiveWindowEndMinutes(_windowEndMinutes);

        bool isActive = ReminderSettingsStore.GetIsActive();
        if (isActive)
        {
            var (_, nextUtcMs) = _service.RescheduleActiveReminder();
            _nextAlarmUtcMs = nextUtcMs;
            UpdateActiveStateUi(true);
        }
#endif

        _isInitializing = true;
        UpdateActiveWindowUi();
        _isInitializing = false;
    }

    private void ActiveWindowSwitch_Toggled(object? sender, ToggledEventArgs e)
    {
        if (_isInitializing)
            return;

        ApplyActiveWindowSettings(e.Value, _windowStartMinutes, _windowEndMinutes);
    }

    private void WindowPresetButton_Clicked(object? sender, EventArgs e)
    {
        if (sender is not Button btn || btn.CommandParameter is not string param)
            return;

        var parts = param.Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int start) || !int.TryParse(parts[1], out int end))
            return;

        ApplyActiveWindowSettings(true, start, end);
    }

    private void WindowTimePicker_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (_isInitializing || e.PropertyName != nameof(TimePicker.Time))
            return;

        if (StartTimePicker.Time is not TimeSpan startTime || EndTimePicker.Time is not TimeSpan endTime)
            return;

        int newStart = ReminderSettingsStore.ToMinuteOfDay(startTime);
        int newEnd = ReminderSettingsStore.ToMinuteOfDay(endTime);

        if (newStart == _windowStartMinutes && newEnd == _windowEndMinutes)
            return;

        ApplyActiveWindowSettings(_activeWindowEnabled, newStart, newEnd);
    }

    private void ApplyNewInterval(int minutes)
    {
        _minutes = ReminderSettingsStore.ClampInterval(minutes);
#if ANDROID
        ReminderSettingsStore.SetIntervalMinutes(_minutes);
        bool isActive = ReminderSettingsStore.GetIsActive();
        if (isActive)
        {
            var (_, nextUtcMs) = _service.StartReminder(_minutes);
            _nextAlarmUtcMs = nextUtcMs;
            UpdateActiveStateUi(true);
        }
#endif
        UpdateIntervalDisplay();
        UpdatePresetHighlights();
    }

    private void PresetButton_Clicked(object? sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string s && int.TryParse(s, out int mins))
            ApplyNewInterval(mins);
    }

    private async void CustomButton_Clicked(object? sender, EventArgs e)
    {
        int hours = 0;
        int mins = 0;

        if (!string.IsNullOrWhiteSpace(CustomHoursEntry.Text) && !int.TryParse(CustomHoursEntry.Text.Trim(), out hours))
        {
            await DisplayAlertAsync("قيمة غير صحيحة", "أدخل عدداً صحيحاً للساعات (0 إلى 23).", "حسناً");
            return;
        }

        if (!string.IsNullOrWhiteSpace(CustomMinutesEntry.Text) && !int.TryParse(CustomMinutesEntry.Text.Trim(), out mins))
        {
            await DisplayAlertAsync("قيمة غير صحيحة", "أدخل عدداً صحيحاً للدقائق (0 إلى 59).", "حسناً");
            return;
        }

        if (hours < 0 || hours > 24 || mins < 0 || mins > 59)
        {
            await DisplayAlertAsync("قيمة غير صحيحة", "الساعات من 0 إلى 24 والدقائق من 0 إلى 59.", "حسناً");
            return;
        }

        int totalMinutes = hours * 60 + mins;
        if (totalMinutes < ReminderSettingsStore.MinIntervalMinutes || totalMinutes > ReminderSettingsStore.MaxIntervalMinutes)
        {
            await DisplayAlertAsync("مدة غير صالحة", "يجب أن تكون المدة الإجمالية بين دقيقة واحدة و24 ساعة (1440 دقيقة).", "حسناً");
            return;
        }

        ApplyNewInterval(totalMinutes);
    }

    private async void StartButton_Clicked(object? sender, EventArgs e)
    {
        if (!_service.HasNotificationPermission())
        {
            bool granted = await _service.RequestNotificationPermissionAsync();
            RefreshPermissionStatuses();
            if (!granted)
            {
                bool openSettings = await DisplayAlertAsync(
                    "صلاحية الإشعارات مطلوبة",
                    "يحتاج التطبيق إلى صلاحية الإشعارات لعرض إشعار التنبيه والتحكم بالصوت في الخلفية.",
                    "فتح الإعدادات",
                    "إلغاء");
                if (openSettings)
                    _service.OpenNotificationSettings();
                return;
            }
        }

        if (!_service.CanScheduleExactAlarms())
        {
            bool openExact = await DisplayAlertAsync(
                "التنبيهات الدقيقة",
                "لم يتم منح صلاحية التنبيهات الدقيقة (Exact Alarms). بدونها قد يتأخر التنبيه أو يتجمع حسب سياسة النظام. هل تريد فتح الإعدادات لتفعيلها؟",
                "فتح الإعدادات",
                "المتابعة بدونها");
            if (openExact)
            {
                _service.OpenExactAlarmSettings();
                return;
            }
        }

        var (scheduledExact, nextUtcMs) = _service.StartReminder(_minutes);
        _nextAlarmUtcMs = nextUtcMs;
        UpdateActiveStateUi(true);
        RefreshPermissionStatuses();

        if (!scheduledExact)
        {
            await DisplayAlertAsync(
                "تنبيه",
                "تم تشغيل التذكير بوضع تقريبي لأن صلاحية التنبيهات الدقيقة غير مفعلة.",
                "حسناً");
        }
    }

    private void StopButton_Clicked(object? sender, EventArgs e)
    {
        _service.StopReminder();
        _nextAlarmUtcMs = 0;
        UpdateActiveStateUi(false);
        UpdateAudioButtons();
    }

    private void StopAudioButton_Clicked(object? sender, EventArgs e)
    {
        _service.StopAlarmAudio();
        UpdateAudioButtons();
    }

    private void SoundPicker_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (_isInitializing || SoundPicker.SelectedIndex < 0 || SoundPicker.SelectedIndex >= _soundOptions.Count)
            return;

        var selected = _soundOptions[SoundPicker.SelectedIndex];

        if (selected.IsCustom)
        {
#if ANDROID
            string path = ReminderSettingsStore.GetCustomSoundPath();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                _ = PickCustomSoundAsync();
                return;
            }
#endif
        }

        _selectedSoundId = selected.Id;
#if ANDROID
        ReminderSettingsStore.SetSelectedSoundId(_selectedSoundId);
#endif
    }

    private async void PickSoundButton_Clicked(object? sender, EventArgs e)
    {
        await PickCustomSoundAsync();
    }

    private async Task PickCustomSoundAsync()
    {
        try
        {
            var audioFileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
            {
                { DevicePlatform.Android, new[] { "audio/mpeg", "audio/wav", "audio/x-wav", "audio/ogg", "audio/mp4", "audio/aac", "audio/*" } }
            });

            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "اختر ملف صوتي للتنبيه (MP3 أو WAV)",
                FileTypes = audioFileTypes
            });

            if (result is null)
            {
                LoadFromSettings();
                return;
            }

            var (success, _, error) = await _service.ImportCustomSoundAsync(result);
            if (!success)
            {
                await DisplayAlertAsync("تعذر استيراد الصوت", error ?? "تأكد من أن الملف صوتي صالح.", "حسناً");
                LoadFromSettings();
                return;
            }

            LoadFromSettings();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("خطأ", $"تعذر فتح منتقي الملفات: {ex.Message}", "حسناً");
        }
    }

    private async void PreviewButton_Clicked(object? sender, EventArgs e)
    {
        if (_service.IsPreviewPlaying)
        {
            _service.StopPreview();
            UpdateAudioButtons();
            return;
        }

#if ANDROID
        string customPath = ReminderSettingsStore.GetCustomSoundPath();
#else
        string customPath = string.Empty;
#endif
        bool started = _service.StartPreview(_selectedSoundId, customPath, _volume);
        UpdateAudioButtons();

        if (!started)
            await DisplayAlertAsync("تعذر التشغيل", "تعذر تشغيل معاينة الصوت المختار.", "حسناً");
    }

    private void VolumeSlider_ValueChanged(object? sender, ValueChangedEventArgs e)
    {
        _volume = ReminderSettingsStore.ClampVolume((float)e.NewValue);
        VolumeValueLabel.Text = $"{Math.Round(_volume * 100)}%";

        if (_isInitializing)
            return;

#if ANDROID
        ReminderSettingsStore.SetVolume(_volume);
#endif
    }

    private void RepeatMinus_Clicked(object? sender, EventArgs e)
    {
        UpdateRepeatCount(_repeatCount - 1);
    }

    private void RepeatPlus_Clicked(object? sender, EventArgs e)
    {
        UpdateRepeatCount(_repeatCount + 1);
    }

    private void UpdateRepeatCount(int newCount)
    {
        _repeatCount = ReminderSettingsStore.ClampRepeatCount(newCount);
        RepeatCountLabel.Text = _repeatCount.ToString();
#if ANDROID
        ReminderSettingsStore.SetRepeatCount(_repeatCount);
#endif
    }

    private void UpdateAudioButtons()
    {
        bool previewing = _service.IsPreviewPlaying;
        PreviewButton.Text = previewing ? "⏹ إيقاف المعاينة" : "🔊 معاينة الصوت";

        bool playingAlarm = _service.IsAlarmAudioPlaying;
        StopAudioButton.IsEnabled = playingAlarm || previewing;
        StopAudioButton.Opacity = (playingAlarm || previewing) ? 1.0 : 0.55;
    }

    private void RefreshPermissionStatuses()
    {
        bool hasNotif = _service.HasNotificationPermission();
        NotificationStatusLabel.Text = hasNotif ? "مفعّلة" : "غير مفعّلة (مطلوبة)";
        NotificationStatusLabel.TextColor = hasNotif ? Color.FromArgb("#15803D") : Color.FromArgb("#B91C1C");
        NotificationActionButton.Text = hasNotif ? "مفعّلة" : "تفعيل";
        NotificationActionButton.BackgroundColor = hasNotif ? Color.FromArgb("#DCFCE7") : Color.FromArgb("#FEE2E2");
        NotificationActionButton.TextColor = hasNotif ? Color.FromArgb("#15803D") : Color.FromArgb("#B91C1C");

        bool canExact = _service.CanScheduleExactAlarms();
        ExactAlarmStatusLabel.Text = canExact ? "مفعّلة" : "غير مفعّلة (قد يؤخر النظام التنبيه)";
        ExactAlarmStatusLabel.TextColor = canExact ? Color.FromArgb("#15803D") : Color.FromArgb("#B45309");
        ExactAlarmActionButton.Text = canExact ? "مراجعة" : "فتح الإعدادات";
        ExactAlarmActionButton.BackgroundColor = canExact ? Color.FromArgb("#DCFCE7") : Color.FromArgb("#FEF3C7");
        ExactAlarmActionButton.TextColor = canExact ? Color.FromArgb("#15803D") : Color.FromArgb("#B45309");

        bool batteryOk = _service.IsIgnoringBatteryOptimizations();
        BatteryStatusLabel.Text = batteryOk ? "مستثنى من قيود البطارية (ممتاز)" : "مقيّد — يُنصح بضبطه على «غير مقيد»";
        BatteryStatusLabel.TextColor = batteryOk ? Color.FromArgb("#15803D") : Color.FromArgb("#B45309");
        BatteryActionButton.Text = batteryOk ? "مراجعة" : "ضبط البطارية";
        BatteryActionButton.BackgroundColor = batteryOk ? Color.FromArgb("#DCFCE7") : Color.FromArgb("#FEF3C7");
        BatteryActionButton.TextColor = batteryOk ? Color.FromArgb("#15803D") : Color.FromArgb("#B45309");
    }

    private async void NotificationAction_Clicked(object? sender, EventArgs e)
    {
        if (!_service.HasNotificationPermission())
        {
            bool granted = await _service.RequestNotificationPermissionAsync();
            RefreshPermissionStatuses();
            if (!granted)
                _service.OpenNotificationSettings();
        }
        else
        {
            _service.OpenNotificationSettings();
        }
    }

    private void ExactAlarmAction_Clicked(object? sender, EventArgs e)
    {
        _service.OpenExactAlarmSettings();
    }

    private void BatteryAction_Clicked(object? sender, EventArgs e)
    {
        _service.OpenBatteryOptimizationSettings();
    }

    private async void CheckUpdateButton_Clicked(object? sender, EventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        UpdateStatusLabel.Text = "جاري التحقق من وجود تحديثات...";
        UpdateStatusLabel.TextColor = Color.FromArgb("#475569");
        InstallUpdateButton.IsVisible = false;

        var result = await _updateService.CheckForUpdateAsync();
        CheckUpdateButton.IsEnabled = true;

        if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            UpdateStatusLabel.Text = result.ErrorMessage;
            UpdateStatusLabel.TextColor = Color.FromArgb("#B45309");
            return;
        }

        if (result.HasUpdate && !string.IsNullOrWhiteSpace(result.ApkDownloadUrl))
        {
            ApplyUpdateFoundUi(result);
        }
        else
        {
            _pendingUpdateApkUrl = null;
            UpdateStatusLabel.Text = $"أنت تستخدم أحدث إصدار ({_updateService.CurrentVersion}).";
            UpdateStatusLabel.TextColor = Color.FromArgb("#15803D");
        }
    }

    private void ApplyUpdateFoundUi(UpdateCheckResult result)
    {
        _pendingUpdateApkUrl = result.ApkDownloadUrl;
        UpdateStatusLabel.Text = $"يتوفر إصدار جديد: {result.LatestVersion}";
        UpdateStatusLabel.TextColor = Color.FromArgb("#15803D");
        InstallUpdateButton.IsVisible = true;
    }

    private async void InstallUpdateButton_Clicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_pendingUpdateApkUrl))
            return;

        InstallUpdateButton.IsEnabled = false;
        CheckUpdateButton.IsEnabled = false;
        UpdateProgressBar.IsVisible = true;
        UpdateProgressBar.Progress = 0;
        UpdateStatusLabel.Text = "جاري تنزيل التحديث...";
        UpdateStatusLabel.TextColor = Color.FromArgb("#1D4ED8");

        var progress = new Progress<double>(p =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                UpdateProgressBar.Progress = p;
                UpdateStatusLabel.Text = $"جاري التنزيل... {Math.Round(p * 100)}%";
            });
        });

        var installResult = await _updateService.DownloadAndInstallAsync(_pendingUpdateApkUrl, progress);

        InstallUpdateButton.IsEnabled = true;
        CheckUpdateButton.IsEnabled = true;
        UpdateProgressBar.IsVisible = false;

        if (installResult.StartedInstaller)
        {
            UpdateStatusLabel.Text = "تم فتح مثبت النظام لإكمال التحديث.";
            UpdateStatusLabel.TextColor = Color.FromArgb("#15803D");
        }
        else
        {
            UpdateStatusLabel.Text = installResult.ErrorMessage ?? "تعذر تثبيت التحديث.";
            UpdateStatusLabel.TextColor = Color.FromArgb("#B45309");
        }
    }
}
