namespace ReminderIntervalApp.Models;

public sealed record SoundOption(
    string Id,
    string DisplayName,
    string? AssetFileName = null,
    bool IsSystemDefault = false,
    bool IsCustom = false);

public static class SoundCatalog
{
    public const string DefaultSoundId = "chime_default";
    public const string SystemSoundId = "system_notification";
    public const string CustomSoundId = "custom";

    public static IReadOnlyList<SoundOption> All { get; } =
    [
        new SoundOption("chime_default", "نغمة الرنين الدافئة (افتراضي)", AssetFileName: "chime_default.wav"),
        new SoundOption("soft_bell", "جرس هادئ مزدوج", AssetFileName: "soft_bell.wav"),
        new SoundOption("digital_alert", "تنبيه رقمي واضح", AssetFileName: "digital_alert.wav"),
        new SoundOption(SystemSoundId, "نغمة إشعارات النظام", IsSystemDefault: true),
        new SoundOption(CustomSoundId, "صوت مخصص من الهاتف", IsCustom: true)
    ];

    public static SoundOption FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return All[0];

        foreach (var option in All)
        {
            if (string.Equals(option.Id, id, StringComparison.Ordinal))
                return option;
        }

        return All[0];
    }
}
