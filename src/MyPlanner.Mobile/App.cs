using MyPlanner.Application.Services;

namespace MyPlanner.Mobile;

public sealed class App(AppLockService appLock) : Microsoft.Maui.Controls.Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new MainPage());
        window.Stopped += (_, _) => appLock.OnEnteredBackground();
        window.Resumed += async (_, _) => await appLock.OnResumedAsync(CancellationToken.None);
        return window;
    }
}
