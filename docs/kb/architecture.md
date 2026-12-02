# Архитектура (фактическая)

Целевая картина — [`docs/DESIGN.md`](../DESIGN.md) §7. Здесь — что реально есть в коде сейчас (после этапа 1).

## Слои и поток

```
Telegram ──long polling──> TelegramPollingService ──> TelegramUpdateMapper ──> команда (Mediator)
                                                                              │
                                             AccessGateBehavior (для IGatedCommand) ──> обработчик
                                                                              │
                     Domain (User, Game, Giveaway, BotSettings) <── репозитории (EF Core, PostgreSQL)
                                                                              │
                     UnitOfWork.SaveChanges ──> доменные события ──> обработчики (сообщения админам/пользователю)

Quartz: EpicCheckJob ──> EpicCheckService ──> IEpicGamesClient (HTTP Epic) ──> справочник/раздачи ──> GiveawayNotifier ──> IBotMessenger
```

Один процесс (`src/EpicFreeGamesBot.Host`). Порядок старта:
1. `DatabaseInitializer` применяет миграции, создаёт настройки и выдаёт код `/claim`.
2. Затем срабатывает сигнал `DatabaseReadiness`.
3. После сигнала стартуют long polling и расписание.

При недоступной БД процесс не падает, а повторяет попытки каждые 5 с; `/health/ready` в это время отвечает 503.

## Конфигурация

| Ключ | Откуда в проде | Локально | Назначение |
|---|---|---|---|
| `ConnectionStrings:Postgres` | compose из `POSTGRES_*` в `.env` | user-secrets | БД. Пусто → падение на старте с понятным сообщением |
| `Telegram:BotToken` | compose из `TELEGRAM_BOT_TOKEN` (`Telegram__BotToken`) | user-secrets | Токен бота. Пусто → бот выключен (предупреждение в логе), остальное работает |
| `Scheduler:Enabled` | не задаётся (по умолчанию `true`) | — | `false` выключает Quartz (так в интеграционных тестах) |
| `Serilog:MinimumLevel` | `appsettings*.json` хоста (без секретов) | — | Уровни логов |

Настройки «на лету» (интервал проверки Epic, страна/язык, часовой пояс, приём заявок, обслуживание) хранятся в таблице `bot_settings`. Создаются при первом старте; менять их можно будет на этапе 3.

## База данных

- PostgreSQL 18, EF Core 10, имена в **snake_case**.
- Таблицы: `users`, `user_games`, `games`, `giveaways`, `bot_settings`, `giveaway_deliveries`, `epic_check_runs`.
- Ключевые индексы:
  - `ix_users_single_owner` (уникальный, `WHERE role = 3`) — Owner ровно один;
  - уникальные `(game_id, starts_at)` у раздач и `(giveaway_id, user_id)` у доставок — рассылка ровно один раз;
  - уникальный `(user_id, game_id)` у статусов игр.
- Коды: `role` — 1 User, 2 Admin, 3 Owner; `status` — 1 Pending, 2 Approved, 3 Rejected, 4 Blocked; `user_games.status` — 1 Collection, 2 Ignored.
- **Аварийно назначить Owner вручную** (DESIGN §3.4):
  ```sql
  update users set role = 3, status = 2 where telegram_id = <id>;
  ```
- Миграции применяются при старте. Новая миграция:
  ```
  dotnet tool restore
  dotnet ef migrations add <Name> --project src/EpicFreeGamesBot.Infrastructure --startup-project src/EpicFreeGamesBot.Host --output-dir Persistence/Migrations
  ```
- На **новой** базе в логе один раз появляется ERR «Failed executing DbCommand … `__EFMigrationsHistory`». Это нормально: EF проверяет, есть ли таблица истории, создаёт её и продолжает.

## Эндпоинты

| Путь | Ответ |
|---|---|
| `GET /health/live` | 200, если процесс жив |
| `GET /health/ready` | 200, если доступна БД; иначе 503 |

## Логи

Serilog: консоль и файл `logs/app-YYYYMMDD.log`, 14 файлов. В контейнере — том `app_logs`. Код `/claim` пишется в лог уровнем WRN при старте без Owner.

## Локальный запуск (машина владельца)

Приложение запускается в Windows, в Podman — только база (и при желании бэкап). Корпоративный сертификат не нужен (issues.md №0).

1. `podman machine start` — если машина Podman не запущена.
2. `podman compose up -d db` — PostgreSQL 18 на `127.0.0.1:5433`, учётные данные из `.env`. Бэкап по желанию: `podman compose up -d db backup`.
3. Один раз задать секреты, подставив свои значения:
   ```
   dotnet user-secrets set "ConnectionStrings:Postgres" "Host=127.0.0.1;Port=5433;Database=<POSTGRES_DB>;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>" --project src/EpicFreeGamesBot.Host
   dotnet user-secrets set "Telegram:BotToken" "<токен от @BotFather>" --project src/EpicFreeGamesBot.Host
   ```
4. `dotnet run --project src/EpicFreeGamesBot.Host` (или профиль `http` в IDE).
   - `http://localhost:5010/health/ready` должен ответить `Healthy`.
   - В логе будет `/claim <код>`, пока Owner не назначен.

Остановить: `podman compose stop`. Данные в томе `db_data`; `podman compose down -v` удаляет их.
Полный стек в контейнерах (`podman compose up -d --build`) на этой сети не собирается из-за TLS-расшифровки. Его проверяет CI.

## Бэкап и восстановление

- **Где лежат:** сервис `backup` раз в сутки (и сразу при старте) пишет `./backups/<db>-YYYYMMDD-HHMMSS.dump` (`pg_dump -Fc`) и удаляет дампы старше 14 дней.
- **Восстановление** в пустую базу (приложение остановлено):
  ```
  podman compose exec -T db pg_restore --clean --if-exists -U <POSTGRES_USER> -d <POSTGRES_DB> < backups/<файл>.dump
  ```

## CI (`.github/workflows/ci.yml`)

На push в `main` и на каждый PR:
1. **Build and test:** restore, build (Release, предупреждения = ошибки), `dotnet test`. Интеграционные тесты работают с Docker на раннере.
2. **Docker image and compose smoke test:** `.env` из шаблона, `docker compose up -d --build`, ожидание `/health/ready`, логи, `down -v`.
