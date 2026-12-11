# Database Design

SQLite-файл `myplanner.db` в закрытом каталоге приложения. Доступ через EF Core. Схему версионирует `SchemaMigrator` с помощью `PRAGMA user_version`.

## Таблицы (версия 2)
```mermaid
erDiagram
    app_settings {
        INTEGER id PK "всегда 1"
        INTEGER theme "0..2"
        INTEGER auto_lock_minutes "1..60"
        INTEGER reduced_motion "0|1"
        TEXT updated_at_utc
    }
    user_profile {
        INTEGER id PK "всегда 1"
        TEXT display_name "1..50"
        TEXT created_at_utc
        TEXT updated_at_utc
    }
    api_cache {
        TEXT cache_key PK "1..300"
        TEXT body "до 2 МБ"
        TEXT fetched_at_utc
    }
```

| Версия | Изменение |
|---|---|
| 1 | `app_settings`, `user_profile` |
| 2 | `api_cache` |
| 3 | зарезервирована для Planning (V0.2.0) |

## Правила миграций
- Каждый шаг выполняется в одной транзакции вместе с обновлением версии.
- Выпущенные шаги не редактируются.
- База с версией новее приложения не открывается (защита от порчи при откате).

## Чего в базе нет
Хеш PIN и счётчики попыток хранятся в SecureStorage.

## Ограничения
База не шифруется; защита опирается на песочницу Android. Резервного копирования пока нет: удаление приложения удаляет данные.
