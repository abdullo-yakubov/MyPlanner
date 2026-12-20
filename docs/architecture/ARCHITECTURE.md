# Architecture

Модульный монолит в одном Android-процессе. Слои по Clean Architecture, внутри слоёв код сгруппирован по предметным областям (`Planning`, `Prayer`, `Finance`…), а интерфейс — по разделам приложения.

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
    WebPreview[tools/WebPreview] -.только для разработки.-> SharedUI
    WebPreview -.-> Infrastructure
```
Domain зависит только от BCL. SharedUI и Application не знают про EF Core, SQLite и MAUI. Это проверяет `MyPlanner.ArchitectureTests`.

## Карта проекта
Где что лежит. Правило: **папка = пространство имён**, у Razor-компонентов тоже.

```text
src/
├─ MyPlanner.Domain/            Правила и расчёты, только BCL. Папка = предметная область:
│                               Planning, Goals, Habits, Finance, Fitness, Prayer, Analytics, SmartPlanning…
├─ MyPlanner.Application/       Сценарии и порты (интерфейсы хранилищ, API, устройства)
│  ├─ Abstractions/             ISettingsStore, ISecureStorage, IPinHasher…
│  ├─ Services/                 SettingsService, PinService, AppLockService, RecordService…
│  ├─ Records/                  общий репозиторий документов (таблица documents)
│  ├─ Planning/ Finance/ Prayer/ Weather/ Integration/ Notifications/ Device/
├─ MyPlanner.Infrastructure/    Реализации портов: Persistence (SQLite, SchemaMigrator), Security, Integration (HTTP + кэш), Backup
├─ MyPlanner.SharedUI/          Весь интерфейс (Razor), не знает про MAUI
│  ├─ Layout/                   Каркас: MainLayout, LockScreen, BottomNav, FabButton
│  ├─ Components/
│  │  ├─ Primitives/            Кирпичики дизайн-системы: Card, StatTile, Icon, BottomSheet, SwipeRow,
│  │  │                         StateView, SkeletonBlock, Freshness
│  │  ├─ Charts/                Графики: BarChart, LineChart, DonutChart, StackedBarChart, Heatmap,
│  │  │                         ProgressRing, ProgressBar + ChartData (точки, цвета, форматирование)
│  │  ├─ Widgets/               Составные блоки: TaskEditor, QuickAdd, QuickNote, JournalForm, TopTasks…
│  │  └─ Base/                  Базовые классы страниц: PlannerPage, FinancePageBase
│  ├─ Pages/                    Экраны по разделам меню «Ещё»
│  │  ├─ Daily/                 Сегодня, план утра, завершение дня, план дня
│  │  ├─ Productivity/          Задачи, канбан, матрица, календарь, шаблоны, цели, привычки, заметки, таймер
│  │  ├─ Faith/                 Намаз, Рамадан, зикр
│  │  ├─ Life/                  Учёба, карьера, люди, погода
│  │  ├─ Health/                Тренировки, самочувствие, сон
│  │  ├─ Money/                 Финансы, бюджеты, отчёт, долги, регулярные платежи
│  │  ├─ Insights/              Аналитика
│  │  ├─ Preferences/           Настройки, профиль, резервные копии, уведомления, «Поделиться»
│  │  └─ Hub/                   «Ещё» и страница «не найдено»
│  ├─ State/                    Состояние интерфейса (тема, плотность, анимации)
│  ├─ Ui.cs, FinanceUi.cs       Форматирование для экрана (даты, длительности, суммы)
│  └─ wwwroot/css/              Дизайн-система «Aurora»: app.css подключает слои tokens…motion
└─ MyPlanner.Mobile/            MAUI-хост: платформенные сервисы, уведомления, виджеты, иконка и заставка
tests/                          Domain · Unit · Component (bUnit) · Integration (SQLite) · Architecture
tools/WebPreview/               Просмотр SharedUI в браузере на временной базе (для разработки)
```

Куда класть новое:

| Что | Куда |
|---|---|
| Правило или расчёт | `Domain/<Область>` + тест в `DomainTests` |
| Сценарий, который читает/пишет данные | `Application/<Область>` или `RecordService` |
| Новый экран | `SharedUI/Pages/<Раздел>` + плитка в `Hub/More.razor` |
| Переиспользуемый блок экрана | `Components/Widgets` |
| Элемент дизайн-системы без бизнес-логики | `Components/Primitives` или `Components/Charts` |
| Шаг схемы SQLite | новый шаг в `SchemaMigrator` (выпущенные не меняются) |

## Интерфейс
```mermaid
flowchart TD
    Routes --> MainLayout
    MainLayout --> LockScreen
    MainLayout --> BottomNav
    MainLayout --> FabButton
    MainLayout --> Page[Pages/*]
    Page -->|наследует| Base[PlannerPage / FinancePageBase]
    Page --> Widgets
    Page --> Charts
    Widgets --> Primitives
    Charts --> ChartData
    Page --> Primitives
    Base --> Services[Application: сервисы]
```
Страницы получают данные только через сервисы Application; компоненты `Primitives` и `Charts` получают готовые значения параметрами и ничего не загружают сами.

## Поток данных
```mermaid
sequenceDiagram
    actor U as Пользователь
    participant P as Страница (SharedUI)
    participant S as Сервис (Application)
    participant D as Domain
    participant I as Infrastructure
    participant DB as SQLite
    U->>P: действие (например, «Сохранить»)
    P->>D: создать/изменить сущность
    D-->>P: Result (ошибка проверки — без исключения)
    P->>S: SaveAsync(сущность)
    S->>I: порт хранилища
    I->>DB: параметризованный запрос
    DB-->>I: ok
    I-->>S: Result
    S-->>P: Result
    P-->>U: обновлённый экран или текст ошибки
```

Внешние API (погода, намаз) идут через `CachedApiFetcher`: сначала кэш, при отсутствии сети показываются сохранённые данные с отметкой свежести (`Freshness`).

## Сервисы
```mermaid
flowchart TD
    LockScreen --> AppLockService
    AppLockService --> PinService
    AppLockService --> SettingsService
    SettingsService --> ISettingsStore
    ProfileService --> IProfileStore
    PinService --> ISecureStorage
    PinService --> IPinHasher
    RecordService --> IDocumentStore
    TaskService --> ITaskStore
    FocusService --> IFocusStore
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
| `ISettingsStore`, `IProfileStore`, `IDocumentStore` | `Infrastructure/Persistence` |
| `IPinHasher` | `Infrastructure/Security/Pbkdf2PinHasher` |
| Уведомления | `Mobile`: `AndroidNotificationScheduler` (AlarmManager) |
| Время | стандартный `TimeProvider` |

## Решения
- Ожидаемые ошибки — `Result` с `DomainError(Code, Message)`; неожиданные исключения логируются на границе сервиса и превращаются в `Result`.
- Миграции выполняются при старте, до первого обращения UI к базе.
- Графики — собственные SVG/CSS-компоненты без JS-библиотек: работают офлайн, уважают «уменьшение движения», доступны экранным дикторам (`aria-label` с текстом значений).
- `MyPlanner.Contracts` не создан: пока нет сервера, контрактам нечего связывать.

См. [ADR 0001](../adr/0001-mobile-first.md), [ADR 0002](../adr/0002-offline-first.md), [дизайн-система](../design/DESIGN_SYSTEM.md).
