# Architecture

Модульный монолит в одном Android-процессе. Слои по Clean Architecture, функции группируются вертикальными срезами внутри слоёв (`Prayer`, `Weather`, `Planning`).

## Общая схема
```mermaid
flowchart LR
    User([Пользователь]) --> Mobile
    subgraph Device[Android-устройство]
        Mobile[Mobile: MAUI + BlazorWebView] --> UI[SharedUI: Razor]
        UI --> App[Application]
        App --> Domain
        Infra[Infrastructure] -.реализует интерфейсы.-> App
        Infra --> DB[(SQLite)]
        Mobile --> Secure[(Android SecureStorage)]
    end
    Infra -->|HTTPS, необязательно| API[Open-Meteo, AlAdhan]
```

## Зависимости проектов
```mermaid
flowchart TD
    Mobile --> SharedUI
    Mobile --> Infrastructure
    SharedUI --> Application
    Infrastructure --> Application
    Application --> Domain
```
Domain зависит только от BCL. SharedUI и Application не знают про EF Core, SQLite и MAUI. Это проверяет `MyPlanner.ArchitectureTests`.

## Основные компоненты
```mermaid
flowchart TD
    MainLayout --> LockScreen
    MainLayout --> BottomNav
    MainLayout --> Pages[Today, Tasks, Timer, Prayer, More, Settings, Profile]
    Pages --> SettingsService
    Pages --> ProfileService
    Pages --> PinService
    LockScreen --> AppLockService
    AppLockService --> PinService
    AppLockService --> SettingsService
    SettingsService --> ISettingsStore
    ProfileService --> IProfileStore
    PinService --> ISecureStorage
    PinService --> IPinHasher
    WeatherService --> CachedApiFetcher
    PrayerService --> CachedApiFetcher
    CachedApiFetcher --> IJsonApiClient
    CachedApiFetcher --> IApiResponseCache
```

## Платформенные интерфейсы
| Интерфейс | Реализация |
|---|---|
| `ISecureStorage` | `Mobile/Services/PlatformSecureStorage` |
| `IConnectivityService` | `Mobile/Services/PlatformConnectivityService` |
| `ISettingsStore`, `IProfileStore` | `Infrastructure/Persistence` |
| `IPinHasher` | `Infrastructure/Security/Pbkdf2PinHasher` |
| `IBackupService`, `INotificationService` | только интерфейсы, реализации запланированы |
| Время | стандартный `TimeProvider` |

## Решения
- Ожидаемые ошибки — `Result` с `DomainError(Code, Message)`; неожиданные исключения логируются на границе сервиса и превращаются в `Result`.
- Миграции выполняются при старте, до первого обращения UI к базе.
- `MyPlanner.Contracts` не создан: пока нет сервера, контрактам нечего связывать.

См. [ADR 0001](../adr/0001-mobile-first.md), [ADR 0002](../adr/0002-offline-first.md).
