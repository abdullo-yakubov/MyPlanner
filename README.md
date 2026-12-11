# MyPlanner

Personal Life Management System: персональное Android-приложение (целевое устройство — Honor 50), работающее без сети и без включённого компьютера.

**Статус:** V0.1.0 в разработке, не выпущена. Фактические результаты проверок — в [docs/PROJECT_STATE.md](docs/PROJECT_STATE.md).

## Стек
.NET 10, .NET MAUI Blazor Hybrid, SQLite + EF Core, Clean Architecture, модульный монолит.

## Структура
| Путь | Назначение |
|---|---|
| `src/MyPlanner.Domain` | Бизнес-правила, без внешних зависимостей |
| `src/MyPlanner.Application` | Сценарии и интерфейсы |
| `src/MyPlanner.Infrastructure` | SQLite, хеширование PIN, HTTP-клиент |
| `src/MyPlanner.SharedUI` | Razor-компоненты и дизайн-система |
| `src/MyPlanner.Mobile` | Android-хост MAUI |
| `tests/` | Domain, Unit, Integration, Architecture, Component |

## Требования
- .NET SDK 10.0.4xx (см. `global.json`).
- Для Android: `dotnet workload install maui-android`, JDK 21, Android SDK.

## Запуск проверок
```powershell
.\scripts\verify.ps1
```

## Запуск на устройстве
```powershell
dotnet build src/MyPlanner.Mobile -f net10.0-android -t:Run
```
Нужны включённая отладка по USB и устройство, видимое в `adb devices`.

## Документация
[Видение](docs/product/PRODUCT_VISION.md) · [Спецификация](docs/product/MASTER_SPECIFICATION.md) · [Бизнес-правила](docs/business/BUSINESS_RULES.md) · [Архитектура](docs/architecture/ARCHITECTURE.md) · [База данных](docs/database/DATABASE_DESIGN.md) · [Дизайн](docs/design/DESIGN_SYSTEM.md) · [Безопасность](docs/security/SECURITY_MODEL.md) · [Тесты](docs/testing/TEST_STRATEGY.md) · [Roadmap](ROADMAP.md)
