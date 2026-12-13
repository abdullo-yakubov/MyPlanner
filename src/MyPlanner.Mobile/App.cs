using MyPlanner.Application.Notifications;
using MyPlanner.Application.Services;

namespace MyPlanner.Mobile;

public sealed class App(AppLockService appLock, ReminderService reminders) : Microsoft.Maui.Controls.Application
{
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new MainPage());
        window.Stopped += async (_, _) =>
        {
            appLock.OnEnteredBackground();

            // Уходя в фон, приложение обновляет системные напоминания и виджеты по последним данным.
            // Ошибка возвращается как Result и не прерывает переход в фон.
            _ = await reminders.RescheduleAsync(CancellationToken.None);
        };
        window.Resumed += async (_, _) => await appLock.OnResumedAsync(CancellationToken.None);
        return window;
    }
}
