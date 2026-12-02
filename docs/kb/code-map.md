# Карта кода

Состояние после **этапа 1** (ядро бота, 2026-12-02, ветка `stage-1-core`). Целевая картина — `docs/DESIGN.md`.
Код прототипа удалён на этапе 0, его можно посмотреть в истории git (коммит `b6246b6`).

## Корень

| Путь | Что это |
|---|---|
| `EpicFreeGamesBot.slnx` | Решение: `src/`, `tests/`, Solution Items |
| `global.json` | SDK 10.0.x; `dotnet test` на Microsoft.Testing.Platform |
| `Directory.Build.props` / `Directory.Packages.props` | Общие свойства (net10.0, предупреждения = ошибки) / все версии NuGet |
| `dotnet-tools.json` | Локальные инструменты: `dotnet-ef` 10.0.15 (`dotnet tool restore`) |
| `compose.yaml` | `app` + `db` (PostgreSQL 18, `127.0.0.1:5433`) + `backup` (pg_dump раз в сутки в `./backups`) |
| `backups/` | Дампы БД (в git только `.gitkeep`) |
| `.env.example` | Шаблон переменных. `.env`, `ngrok.yml` — **не открывать** |
| `.github/workflows/ci.yml` | CI: сборка и тесты; образ и compose-smoke |

## src/EpicFreeGamesBot.Domain — модель (DESIGN §6)

| Путь | Что это |
|---|---|
| `SeedWork/` | `Entity` (UUID v7, события), `ValueObject`, `Enumeration`, `IAggregateRoot`, `IUnitOfWork`, `DomainException`, события |
| `Users/User.cs` | Агрегат пользователя: `Register`, `Approve`/`Reject` (только из Pending), `BecomeOwner`, уведомления вкл/выкл, статусы игр (`SetGameStatus`/`ClearGameStatus`) |
| `Users/UserGame.cs` | Связь «пользователь — игра»: `UserGameStatus` (Collection/Ignored), `GameSource` |
| `Users/UserRole.cs`, `UserStatus.cs`, `UserEvents.cs` | Роли User/Admin/Owner, статусы Pending/Approved/Rejected/Blocked, события UserRegistered/Approved/Rejected |
| `Games/Game.cs`, `TitleNormalizer.cs` | Справочник игр (Epic-id или нормализованное название), нормализация названий (§5.2) |
| `Giveaways/Giveaway.cs` | Раздача (GameId, StartsAt, EndsAt, NotifiedAt) |
| `Settings/BotSettings.cs` | Настройки на лету (singleton-запись), значения по умолчанию |
| `*/I*Repository.cs` | Интерфейсы репозиториев (по одному на агрегат) |

## src/EpicFreeGamesBot.Application — сценарии

| Путь | Что это |
|---|---|
| `Abstractions/` | Порты: `IBotMessenger` (+ `BotMessage`, `InlineButton`, `RecipientUnavailableException`), `IEpicGamesClient`, `IGiveawayDeliveryLog`, `IEpicCheckLog` |
| `Bot/BotTexts.cs` | **Все тексты бота** |
| `Bot/CallbackData.cs`, `Keyboards.cs` | Формат `callback_data` (`c:`/`i:`/`u:`/`ap:`/`rj:` + guid, `x` — без действия) и наборы кнопок |
| `Bot/GiveawayMessageFormatter.cs`, `DisplayTime.cs` | Сообщение о раздаче (HTML, ссылка, «бесплатно до» по Ташкенту) |
| `Bot/Commands/BotCommands.cs` | Команды Mediator: Start, ClaimOwner, Help, ShowFreeGames, Unknown, GameButton, ModerationButton, BotBlocked, NoopButton |
| `Bot/Commands/AccessGateBehavior.cs` | Pipeline behavior для `IGatedCommand`: режим обслуживания, только одобренные, обновление имени, сохранение |
| `Bot/Commands/*Handlers.cs` | Обработчики команд |
| `Giveaways/EpicCheckService.cs` | Проверка Epic: справочник, раздачи, первый запуск без рассылки, рассылка, журнал, алерты (§5.1) |
| `Giveaways/GiveawayNotifier.cs` | «Кому что показывать» (§5.3), журнал доставок, отключение уведомлений при 403 |
| `Giveaways/AdminNotifier.cs` | Сообщения всем Admin/Owner |
| `Owner/OwnerClaimCodeStore.cs` | Одноразовый код `/claim` в памяти, 5 попыток |
| `Users/UserEventHandlers.cs` | Обработчики событий: заявка → админам; одобрена → приветствие + раздачи; отклонена → сообщение |
| `DomainEvents/DomainEventDispatcher.cs` | Публикация доменных событий внутри процесса |
| `DependencyInjection.cs` | `AddApplication()` |

## src/EpicFreeGamesBot.Infrastructure

| Путь | Что это |
|---|---|
| `Persistence/AppDbContext.cs`, `Configurations/`, `Migrations/` | EF Core + Npgsql, snake_case, миграция `InitialCreate` |
| `Persistence/Repositories.cs`, `UnitOfWork.cs` | Репозитории, журналы доставок и проверок; UoW публикует события после сохранения |
| `Persistence/Records/` | Технические таблицы `giveaway_deliveries`, `epic_check_runs` |
| `Persistence/DatabaseInitializer.cs` | Старт: миграции, настройки по умолчанию, код `/claim` в лог; повтор каждые 5 с; `DatabaseReadiness` — сигнал для бота и задач |
| `Persistence/DesignTimeDbContextFactory.cs` | Для `dotnet ef` без секретов |
| `Epic/EpicPromotionsParser.cs`, `EpicGamesClient.cs` | Разбор ответа Epic (чистая функция) и HTTP-клиент |
| `Telegram/TelegramUpdateMapper.cs` | Апдейт Telegram → команда (только личные чаты) |
| `Telegram/TelegramPollingService.cs` | Long polling (снимает старый webhook), обработка апдейта в своём scope |
| `Telegram/TelegramBotMessenger.cs` | `IBotMessenger` через Telegram (фото с запасным текстом, 403 → `RecipientUnavailableException`); `DisabledBotMessenger` без токена |
| `Scheduling/Jobs.cs` | Quartz: `EpicCheckJob`, `CleanupJob` (журнал проверок старше 30 дней), `JobScheduler` (интервал из настроек, `RescheduleEpicCheckAsync`) |
| `DependencyInjection.cs` | `AddInfrastructure()`; флаги: токен бота, `Scheduler:Enabled` |

## src/EpicFreeGamesBot.Host

`Program.cs` — Serilog, `AddApplication`, `AddInfrastructure`, `AddMediator` (scoped, обработчики из Application), `/health/live`, `/health/ready`. `Dockerfile`.

## tests/

| Проект | Что проверяет |
|---|---|
| `UnitTests` (64) | SeedWork; домен (пользователь, игры, раздачи, нормализация); разбор Epic на реальном ответе `Epic/Fixtures/free-games-2026-12-02.json` и синтетических случаях; `CallbackData`, кнопки, формат сообщения; код `/claim`; разбор апдейтов Telegram |
| `IntegrationTests` (5) | Health-эндпоинты; сценарии на настоящем PostgreSQL (Testcontainers) с фейками Telegram и Epic: `/claim` → заявка → одобрение → кнопки → `/free`; рассылка ровно один раз с учётом игнора; алерт на 3-й ошибке Epic и восстановление |
