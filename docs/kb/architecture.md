# Архитектура (фактическая)

Целевая картина — [`docs/DESIGN.md`](../DESIGN.md) §7. Здесь — что реально есть в коде сейчас (после этапа 0).

## Слои

```
Host  ──>  Infrastructure  ──>  Application  ──>  Domain
(веб-хост, логи,   (EF Core + Npgsql,    (пока пусто)     (SeedWork)
 health-эндпоинты)  проверка БД)
```

Один процесс: `src/EpicFreeGamesBot.Host`. Бота, long polling, Quartz и API Mini App пока нет (этапы 1–2).

## Конфигурация

| Ключ | Откуда в проде | Назначение |
|---|---|---|
| `ConnectionStrings:Postgres` (env `ConnectionStrings__Postgres`) | собирается в `compose.yaml` из `POSTGRES_*` в `.env` | БД. Пусто → приложение падает на старте с понятным сообщением |
| `Serilog:MinimumLevel` | `appsettings*.json` хоста (без секретов) | Уровни логов |

Локальная разработка: строку подключения задавать через `dotnet user-secrets` (проект Host) или переменную окружения. Порт — `http://localhost:5010` (профиль `http`).

## Эндпоинты

| Путь | Ответ |
|---|---|
| `GET /health/live` | 200, если процесс жив (проверки не выполняются) |
| `GET /health/ready` | 200, если доступна БД (`AddDbContextCheck`); иначе 503 |

## Логи

Serilog: консоль (видно в `docker compose logs`) и файл `logs/app-YYYYMMDD.log` с ротацией по дням, 14 файлов.
В контейнере каталог `/app/logs` вынесен в том `app_logs`. Запросы логируются через `UseSerilogRequestLogging`.

## Развёртывание

- `docker compose up -d --build` из корня. Нужен `.env` по шаблону `.env.example`.
- `db`: `postgres:18-alpine`, данные в томе `db_data` (для PG 18 монтируется `/var/lib/postgresql`), healthcheck `pg_isready`. `app` стартует после того, как `db` здорова.
- `app` публикуется только на `127.0.0.1:8080`, снаружи сервера недоступен.
- Образ: многоэтапный, `sdk:10.0` → `aspnet:10.0`, непривилегированный пользователь `$APP_UID`.

## CI (`.github/workflows/ci.yml`)

На push в `main` и на каждый PR:
1. **Build and test:** restore, build (Release, предупреждения = ошибки), `dotnet test` (интеграционные — с Docker на раннере).
2. **Docker image and compose smoke test:** `.env` из шаблона с тестовым паролем, `docker compose up -d --build`, ожидание `/health/ready`, логи, `down -v`.
