using MyPlanner.Domain.Settings;

namespace MyPlanner.SharedUI.State;

/// <summary>Текущее оформление. Страница настроек меняет его, а макет перерисовывается без перезапуска.</summary>
public sealed class AppearanceState
{
    public AppSettings Current { get; private set; } = AppSettings.Default;

    public event Action? Changed;

    public void Apply(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Current = settings;
        Changed?.Invoke();
    }
}
