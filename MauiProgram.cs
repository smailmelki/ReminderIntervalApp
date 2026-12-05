using ReminderIntervalApp.Services;

namespace ReminderIntervalApp;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddSingleton<ReminderService>();
        builder.Services.AddSingleton<AppUpdateService>();
        builder.Services.AddTransient<MainPage>();

        return builder.Build();
    }
}
