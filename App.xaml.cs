namespace ReminderIntervalApp;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var mainPage = _services.GetRequiredService<MainPage>();
        var navPage = new NavigationPage(mainPage)
        {
            BarBackgroundColor = Color.FromArgb("#1D4ED8"),
            BarTextColor = Colors.White
        };
        return new Window(navPage);
    }
}
