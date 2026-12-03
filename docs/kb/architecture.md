# Архитектура (фактическая)

Целевая картина — [`docs/DESIGN.md`](../DESIGN.md) §7. Здесь — что реально есть в коде сейчас (этап 1 + этап 2 в ветке `stage-2-mini-app`).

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

Mini App (GitHub Pages) ──XHR + Authorization: tma <initData>──> ngrok ──> /api (Minimal API)
   ──> TelegramInitDataAuthenticationHandler (подпись, свежесть, поиск пользователя) ──> политика User
   ──> Mediator-запросы/команды Application/MiniApp ──> IMiniAppQueries (проекции) / агрегат User + UnitOfWork
```

Источник правды для статусов игр — БД: кнопки в чате и Mini App меняют одни и те же записи `user_games`.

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
| `MiniApp:Url` | compose из `MINIAPP_URL` (`MiniApp__Url`) | user-secrets | Адрес фронта на Pages (только https). Из него — origin для CORS и адрес кнопки меню бота. Пусто → CORS никого не пускает, кнопка меню не ставится (предупреждение в логе) |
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

### API Mini App (`/api`, этап 2)

Все эндпоинты требуют `Authorization: tma <initData>` и политику `User` (пользователь найден и `Approved`).
Ответы: 401 — нет заголовка, плохая подпись, `initData` старше 24 ч; 403 — подпись верна, но пользователя нет или он не одобрен;
503 — режим обслуживания (кроме Admin/Owner). Перечисления в JSON — строками в camelCase.

| Метод и путь | Что делает |
|---|---|
| `GET /api/me` | `id`, `name`, `username`, `role` (`user`/`admin`/`owner`), `notificationsEnabled`, `timeZone` (для дат на фронте) |
| `PATCH /api/me/notifications` | `{ "enabled": bool }` → 204 |
| `GET /api/my/games?status=collection\|ignored&sort=added\|title&q=` | Коллекция или игнор: `id`, `title`, `imageUrl`, `storeUrl`, `addedAt`, `source` (`giveaway`/`import`/`catalog`). По умолчанию `sort=added` (новые сверху) |
| `PUT /api/my/games/{gameId}` | `{ "status": "collection\|ignored" }` → 204; 404 — нет игры. Новая запись получает источник `catalog`, у существующей источник сохраняется |
| `DELETE /api/my/games/{gameId}` | Снять статус → 204 (и если статуса не было) |
| `GET /api/giveaways?q=&page=` | Каталог: только игры с раздачами, по 20, новые сверху; `giveaways` (даты UTC, новые сверху), `isActive`, `myStatus`; `total` |

Поиск (`q`) идёт по нормализованному названию (без регистра, ™/®/©, пунктуации — как сопоставление игр).
Аутентификация — `src/EpicFreeGamesBot.Host/MiniApp/TelegramInitDataAuthentication.cs`, проверка подписи — `src/EpicFreeGamesBot.Infrastructure/Telegram/TelegramInitData.cs`.
Политики `Admin` и `Owner` — для админ-панели (ниже).

### API админ-панели (`/api/admin`, этап 3)

Политика `Admin` (одобренный Admin или Owner); роли и настройки — `Owner`. Режим обслуживания админов не касается.
Правила «кто над кем» (DESIGN §6.2) — в агрегате `User` (`ChangeStatus`, `ChangeRole`).
Ответы: 400 — неверное значение (в `errors` по полям), 403 — нет права (над собой, над Owner, Admin меняет роль),
404 — нет пользователя, 409 — переход не предусмотрен (например, отклонить одобренного).

| Метод и путь | Что делает |
|---|---|
| `GET /api/admin/users?status=` | Пользователи, новые сверху (`status`: `pending`, `approved`, `rejected`, `blocked`; без него — все): `id`, `telegramId`, `name`, `username`, `role`, `status`, `notificationsEnabled`, `createdAt`, `statusChangedAt`, `collectionCount`, `ignoredCount` |
| `PATCH /api/admin/users/{id}/status` | `{ "status": … }` — `approved`, `rejected` или `blocked` → 204. Переходы: Pending → Approved/Rejected/Blocked; Approved → Blocked; Rejected → Approved/Blocked; Blocked → Approved. Сообщения пользователю — как из чата (одобрена + текущие раздачи, отклонена) и «доступ восстановлен» при разблокировке; при блокировке сообщения нет |
| `PATCH /api/admin/users/{id}/role` | Owner: `{ "role": … }` — `admin` или `user` → 204. Админом можно сделать только одобренного; Owner не передаётся. Пользователю — сообщение о роли |
| `GET /api/admin/status` | `version`, `startedAt`, `schedulerEnabled`, `checkRunning`, `epicCheckIntervalMinutes`, `nextCheckAt`, `lastCheck`, `recentErrors` (5 последних), `counts` |
| `POST /api/admin/epic-check` | «Проверить Epic сейчас» → 202 (Quartz `TriggerJob`; параллельно с идущей проверкой не выполнится); 503 — планировщик выключен |
| `GET /api/admin/settings`, `PUT /api/admin/settings` | Owner. Все поля: `epicCheckIntervalMinutes` (15…1440), `epicCountry` (2 буквы), `epicLocale` (`ru`, `en-US`), `timeZoneId` (IANA), `registrationOpen`, `maintenanceMode`. PUT → 200 с новыми настройками |

**Новый интервал без перезапуска:** `PUT /settings` → событие `SettingsChanged` → `SettingsChangedHandler` → `IEpicCheckScheduler.RescheduleAsync`
(`QuartzEpicCheckScheduler`): следующая проверка — через новый интервал после прошлой плановой, а если этот момент уже прошёл — сразу.

### Excel (`/api/excel`, этап 4)

Та же группа `/api` (политика `User`, режим обслуживания). ClosedXML — `Infrastructure/Excel/ClosedXmlExcelService.cs`.

| Метод и путь | Что делает |
|---|---|
| `POST /api/excel/template` | Шаблон .xlsx приходит в чат с ботом → 202. Лист «Игры» (Название*, Ссылка на Epic, Статус с выпадающим списком) и лист «Как заполнить» |
| `POST /api/excel/export` | Коллекция и игнор одним листом (Название, Ссылка на Epic, Статус, Дата добавления в поясе бота) → 202 |
| `POST /api/excel/import` | multipart, поле `file`, только `.xlsx`, до 5 МБ (413), до 5000 строк → 200 `{ added, alreadyHad, failed, errors: [{ row, reason }] }`; файл не принят целиком → 400 с причиной |

409 у шаблона и экспорта — бот заблокирован пользователем, файл не доставить.

**Чтение файла:** заголовок ищется в первых 10 строках, колонки — по названию в любом порядке («Название»/«Игра»/«Title»,
«Ссылка…»/«Link»/«URL», «Статус»/«Status»; регистр и `*` не важны). Пустые строки пропускаются. Если отдельной ссылки нет,
берётся гиперссылка из ячейки названия. Статус: пусто или «Коллекция» → коллекция, «Игнор»/«Игнорировать» → игнор.

**Сопоставление (DESIGN §5.2):** slug из ссылки (`store.epicgames.com/<язык>/p/<slug>`, старый `…/product/<slug>`) → нормализованное
название (самая ранняя игра с таким названием). Не нашлась — `Game.FromImport`; найденной игре без slug он дописывается.
Справочник для импорта загружается целиком (`IGameRepository.GetAllAsync`), сохранение — одно в конце.
**Ничего не перезаписывается:** игра со статусом и повтор в файле — «уже было». Ошибки строк: нет названия, неизвестный статус,
ссылка не на страницу игры Epic. Раздача импортированной игры потом находит её по названию и дописывает Epic-id.

**CORS:** только origin из `MiniApp:Url`; заголовки `Authorization`, `Content-Type`, `ngrok-skip-browser-warning`; методы GET/POST/PUT/PATCH/DELETE.

**Кнопка меню:** при каждом старте long polling бот вызывает `setChatMenuButton` (текст «Коллекция», адрес `MiniApp:Url`).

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
   dotnet user-secrets set "MiniApp:Url" "https://<github-логин>.github.io/EpicFreeGamesBot/" --project src/EpicFreeGamesBot.Host
   ```
4. `dotnet run --project src/EpicFreeGamesBot.Host` (или профиль `http` в IDE).
   - `http://localhost:5010/health/ready` должен ответить `Healthy`.
   - В логе будет `/claim <код>`, пока Owner не назначен.

Остановить: `podman compose stop`. Данные в томе `db_data`; `podman compose down -v` удаляет их.
Полный стек в контейнерах (`podman compose up -d --build`) на этой сети не собирается из-за TLS-расшифровки. Его проверяет CI.

## Mini App: фронт, туннель, публикация

- **Фронт** — `web/` (React 19 + TypeScript + Vite, `@telegram-apps/sdk-react` v3). Подробно — `web/README.md`.
  - Публикация: `.github/workflows/pages.yml` при push в `main` с изменениями в `web/**` (или вручную) → GitHub Pages.
    Адрес API берётся из переменной репозитория `API_BASE_URL` (без неё сборка падает с понятной ошибкой).
  - Локально: `cd web && npm ci && npm run dev` — Vite проксирует `/api` на `http://localhost:5010`. Вне Telegram приложение
    показывает «Откройте приложение из Telegram»: без подписанного `initData` API не пускает.
- **Туннель** — сервис `ngrok` в compose (профиль `tunnel`):
  1. В `.env`: `NGROK_AUTHTOKEN`, `NGROK_DOMAIN` (без `https://`), `NGROK_UPSTREAM` пустой (контейнер `app`).
  2. Всё в контейнерах (на домашнем ПК работает): `podman compose --profile tunnel up -d --build app ngrok`.
     Инспектор запросов — http://127.0.0.1:4040. Логи бота — `podman logs -f epic-free-games-bot-app-1`.
  3. Проверка: `https://<домен>/health/live` → `Healthy`.
  - `dotnet run` + ngrok в контейнере **не работает**: Kestrel слушает только `localhost`, а `host.containers.internal`
    из контейнера ведёт на адрес сети WSL (проверено 2026-12-03). Для отладки API без туннеля `dotnet run` по-прежнему годится.
  - Проверено 2026-12-03: образ `ngrok/ngrok:3` и бесплатный домен работают; CORS-preflight через ngrok проходит без страницы-предупреждения.
- **Однократно** (DESIGN §9): GitHub Pages (Source: GitHub Actions), переменная `API_BASE_URL`, `MINIAPP_URL` в `.env`
  и `MiniApp:Url` в user-secrets. В BotFather отдельно ничего настраивать не нужно: кнопку меню ставит сам бот.

## Бэкап и восстановление

- **Где лежат:** сервис `backup` раз в сутки (и сразу при старте) пишет `./backups/<db>-YYYYMMDD-HHMMSS.dump` (`pg_dump -Fc`) и удаляет дампы старше 14 дней.
- **Восстановление** в пустую базу (приложение остановлено):
  ```
  podman compose exec -T db pg_restore --clean --if-exists -U <POSTGRES_USER> -d <POSTGRES_DB> < backups/<файл>.dump
  ```

## CI (`.github/workflows/ci.yml`)

На push в `main` и на каждый PR:
1. **Build and test:** restore, build (Release, предупреждения = ошибки), `dotnet test`. Интеграционные тесты работают с Docker на раннере.
2. **Mini App lint and build:** `npm ci`, `npm run lint` (oxlint), `npm run build` (tsc + Vite) в `web/`.
3. **Docker image and compose smoke test:** `.env` из шаблона, `docker compose up -d --build`, ожидание `/health/ready`, логи, `down -v`;
   затем проверка серверных файлов `deploy/` (`compose config`, shellcheck).
4. **Publish image to GHCR** — только push в `main` после трёх задач выше: образ `ghcr.io/romasakh27/epic-free-games-bot`
   с тегами `latest` и `sha-<коммит>`, версия приложения `1.0.0+<коммит>`. Сервер забирает его сам — см. [deployment.md](deployment.md).
