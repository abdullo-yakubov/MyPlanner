namespace MyPlanner.Application.Device;

/// <summary>Возможности устройства, нужные интерфейсу.</summary>
public interface IDeviceFeatures
{
    bool SupportsKeepScreenOn { get; }

    void SetKeepScreenOn(bool keepOn);
}

/// <summary>Системная биометрия. Дополняет PIN-код, но не заменяет его.</summary>
public interface IBiometricAuthenticator
{
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>true — пользователь подтвердил личность; false — отказ, отмена или ошибка.</summary>
    Task<bool> AuthenticateAsync(string title, CancellationToken cancellationToken);
}

/// <summary>
/// Диктовка системным распознавателем. Приложение не получает доступ к микрофону и не хранит звук,
/// но сам распознаватель может отправлять его на свои серверы — интерфейс предупреждает об этом.
/// </summary>
public interface ISpeechInput
{
    bool IsSupported { get; }

    /// <summary>Распознанный текст или null, если пользователь отменил диктовку.</summary>
    Task<string?> ListenAsync(string prompt, CancellationToken cancellationToken);
}

/// <summary>
/// Короткий тактильный отклик на завершённое действие (задача выполнена, привычка отмечена).
/// Уважает системные настройки вибрации и не требует разрешений.
/// </summary>
public interface IHapticFeedback
{
    void Confirm();
}

/// <summary>
/// Текст виджетов главного экрана. DayDone / DayTotal — прогресс задач дня для виджета-кольца
/// (только числа, поэтому безопасно показывать и при включённом PIN-коде).
/// </summary>
public sealed record WidgetSnapshot(
    string Tasks, string NextPrayer, string DaySchedule, int DayDone = 0, int DayTotal = 0, string Stamp = "");

public interface IWidgetPublisher
{
    void Publish(WidgetSnapshot snapshot);
}

/// <summary>Заглушка для платформ без этих функций (тесты, будущий веб-хост).</summary>
public sealed class UnsupportedDevice : IDeviceFeatures, IBiometricAuthenticator, IWidgetPublisher, ISpeechInput, IHapticFeedback
{
    public bool SupportsKeepScreenOn => false;

    public void SetKeepScreenOn(bool keepOn)
    {
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> AuthenticateAsync(string title, CancellationToken cancellationToken) => Task.FromResult(false);

    public void Publish(WidgetSnapshot snapshot)
    {
    }

    public bool IsSupported => false;

    public Task<string?> ListenAsync(string prompt, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public void Confirm()
    {
    }
}

/// <summary>
/// Переходы, пришедшие извне: ярлык, виджет, уведомление, deep link или «Поделиться».
/// Хранит последний запрос, пока интерфейс не будет готов его обработать (в том числе после экрана блокировки).
/// </summary>
public sealed class AppInbox
{
    public const int MaxSharedTextLength = 4000;

    private static readonly HashSet<string> Routes = new(StringComparer.Ordinal)
    {
        string.Empty, "tasks", "calendar", "prayer", "ramadan", "dhikr", "study", "career", "people",
        "habits", "goals", "sleep", "notes", "weather", "notifications", "share",
        "finance", "finance/recurring", "fitness", "analytics", "smart-plan",
    };

    private string? _route;

    public event Action? Changed;

    public string? SharedText { get; private set; }

    /// <summary>Текущий раздел: платформа сохраняет его для восстановления после гибели процесса.</summary>
    public string? LastRoute { get; set; }

    /// <summary>Внешние ссылки не доверенные: принимаются только известные разделы без параметров.</summary>
    public bool Open(string? route)
    {
        var path = route?.Trim('/') ?? string.Empty;
        if (!Routes.Contains(path))
        {
            return false;
        }

        _route = path;
        Changed?.Invoke();
        return true;
    }

    public void Share(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        var trimmed = text.Trim();
        SharedText = trimmed[..Math.Min(trimmed.Length, MaxSharedTextLength)];
        Open("share");
    }

    public string? TakeRoute() => Interlocked.Exchange(ref _route, null);

    public void ClearSharedText() => SharedText = null;
}
