# Project State

Обновлено: 2026-12-11. Статус V0.1.0: **PARTIAL**, версия не объявлена.

## Статус проверок
| Проверка | Статус | Комментарий |
|---|---|---|
| dotnet restore | PASS | `MyPlanner.Core.slnf` (всё, кроме Mobile) |
| dotnet build | PASS | 0 предупреждений, 0 ошибок |
| dotnet test | PASS | 84/84: unit 55, domain 7, component 7, integration 4, architecture 11 |
| dotnet format --verify-no-changes | PASS | |
| Уязвимые NuGet-пакеты | PASS | не найдены (без Mobile) |
| Миграции SQLite | PASS | integration-тесты на временной базе |
| Сохранение настроек после перезапуска | PARTIAL | проверено новым DI-контейнером поверх той же базы, не перезапуском приложения |
| Навигация и темы | PARTIAL | component-тесты и скриншоты веб-рендера `SharedUI` на 390px (светлая и тёмная тема); не на Android |
| Android Debug build | BLOCKED | нет MAUI workload, Android SDK, JDK; проект `Mobile` ни разу не компилировался |
| Запуск приложения | BLOCKED | нужна Android-сборка |
| Устройство через ADB | BLOCKED | ADB отсутствует |
| GitHub Actions | NOT RUN | каталог не является git-репозиторием, push не выполнялся |

## Следующие шаги
1. Установить (с разрешения владельца) workload `maui-android`, JDK 21, Android SDK.
2. Собрать APK, исправить ошибки `Mobile`, пройти проверки на Honor 50.
3. Подключить git к удалённому репозиторию, не теряя его историю; после push проверить CI.

## Параллельная работа
Заделы V0.2.0 (`Planning`) и V0.3.0 (`Prayer`, `Weather`, `Integration`, `UnitTests`) пишутся отдельными сессиями в том же каталоге. Результаты выше относятся к состоянию каталога на момент проверки.
