# MyPlanner

Персональный планировщик одного пользователя. Android first, offline-first, интерфейс на русском, код на английском.

## Начало работы
1. Прочитай [docs/PROJECT_STATE.md](docs/PROJECT_STATE.md) — что реально проверено.
2. Открывай только документы, относящиеся к задаче (`docs/`).

## Команды
- Всё без Android: `.\scripts\verify.ps1` (restore, build, test, format)
- Android (нужны workload `maui-android`, JDK, Android SDK): `dotnet build src/MyPlanner.Mobile -f net10.0-android`

## Правила
- Зависимости: `Mobile → SharedUI, Infrastructure → Application → Domain`. Domain использует только BCL. Это проверяют ArchitectureTests.
- Версии пакетов задаются только в `Directory.Packages.props`. Предупреждения компилятора считаются ошибками.
- Ожидаемые ошибки возвращаются как `Result` / `DomainError`, а не исключения.
- Время — только через `TimeProvider`.
- Схема SQLite: новый шаг в `SchemaMigrator`; выпущенные шаги не меняются.
- В логах нет PIN, имён, координат, URL с параметрами.
- Нереализованные функции в UI помечаются как запланированные.
- Без платных AI API, рекламы, микросервисов. Изучение ислама — отдельный проект NUR.
- Без разрешения: никаких push, тегов, релизов.
- После завершения модуля обновляй `docs/PROJECT_STATE.md` и `docs/IMPLEMENTATION_TRACKER.md`.
