# Test Strategy

| Проект | Что проверяет |
|---|---|
| `MyPlanner.DomainTests` | доменные правила планирования (повторы задач) |
| `MyPlanner.UnitTests` | правила PIN и автоблокировки, разбор ответов API, кэш, повторы запросов, правила намаза |
| `MyPlanner.IntegrationTests` | миграции на временной SQLite-базе, сохранение после перезапуска, PBKDF2 |
| `MyPlanner.ArchitectureTests` | направление зависимостей |
| `MyPlanner.ComponentTests` | bUnit: навигация, состояния, тема, экран блокировки |

## Quality Gate
1. `.\scripts\verify.ps1`
2. Android Debug build.
3. На устройстве: запуск, пять вкладок, три темы, сохранение настроек после перезапуска, PIN и автоблокировка, режим без сети, увеличенный шрифт.

Статусы: PASS, FAIL, BLOCKED, NOT RUN. Версия объявляется только после PASS обязательных пунктов.
