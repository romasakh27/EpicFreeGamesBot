# Карта кода

Состояние после этапов 1–4 (ядро бота, Mini App, админ-панель, Excel; 2026-12-02…03). Целевая картина — `docs/DESIGN.md`.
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
| `.github/workflows/ci.yml` | CI: сборка и тесты .NET; линт и сборка `web/`; образ и compose-smoke |
| `.github/workflows/pages.yml` | Публикация `web/` на GitHub Pages (push в `main` с изменениями в `web/**` или вручную) |
| `web/` | Mini App: React + TypeScript + Vite. Карта файлов — `web/README.md` |
| `deploy/` | Сервер: `compose.yaml` (образ из GHCR), `.env.example`, `runner-deploy.sh` (шаг задачи «Выкладка на сервер» на self-hosted runner), `update.sh` (установка `sha-<7>` с бэкапом и откатом), `check-workflows.py` и `lint-repo.sh` (проверки задачи `lint`), `tests/` (тесты с заглушками). Подробно — `docs/kb/deployment.md` |
| `.gitattributes` | `*.sh` — всегда LF |

## src/EpicFreeGamesBot.Domain — модель (DESIGN §6)

| Путь | Что это |
|---|---|
| `SeedWork/` | `Entity` (UUID v7, события), `ValueObject`, `Enumeration`, `IAggregateRoot`, `IUnitOfWork`, `DomainException`, события |
| `Users/User.cs` | Агрегат пользователя: `Register`, `Approve`/`Reject` (только из Pending, кнопки в чате), `ChangeStatus`/`ChangeRole` (админ-панель, правила §6.2 → `UserChangeResult`), `BecomeOwner`, уведомления вкл/выкл, статусы игр (`SetGameStatus`/`ClearGameStatus`) |
| `Users/UserGame.cs` | Связь «пользователь — игра»: `UserGameStatus` (Collection/Ignored), `GameSource` |
| `Users/UserRole.cs`, `UserStatus.cs`, `UserEvents.cs`, `UserAdministration.cs` | Роли User/Admin/Owner, статусы Pending/Approved/Rejected/Blocked, события UserRegistered/Approved/Rejected/Unblocked/RoleChanged, `UserChangeResult` |
| `Games/Game.cs`, `TitleNormalizer.cs` | Справочник игр (Epic-id или нормализованное название; `FromEpic`, `FromImport`, `AttachSlug`), нормализация названий (§5.2) |
| `Giveaways/Giveaway.cs` | Раздача (GameId, StartsAt, EndsAt, NotifiedAt) |
| `Settings/BotSettings.cs` | Настройки на лету (singleton-запись): значения по умолчанию, `Validate`, `Update` → событие `SettingsChanged` |
| `*/I*Repository.cs` | Интерфейсы репозиториев (по одному на агрегат) |

## src/EpicFreeGamesBot.Application — сценарии

| Путь | Что это |
|---|---|
| `Abstractions/` | Порты: `IBotMessenger` (+ `BotMessage`, `BotDocument` для файлов, `InlineButton`, `RecipientUnavailableException`), `IEpicGamesClient`, `IGiveawayDeliveryLog`, `IEpicCheckLog`, `IEpicCheckScheduler` (расписание проверки Epic) |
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
| `MiniApp/MiniAppContracts.cs` | DTO ответов API и порт `IMiniAppQueries` (чтение проекциями) |
| `MiniApp/MiniAppHandlers.cs` | Запросы и команды Mediator для Mini App: профиль, уведомления, мои игры, смена/снятие статуса, каталог |
| `Admin/AdminContracts.cs` | DTO админ-панели и порт `IAdminQueries` |
| `Admin/AdminHandlers.cs` | Админка: список пользователей, смена статуса и роли, статус бота, «Проверить Epic сейчас», чтение и сохранение настроек |
| `Admin/AdminEventHandlers.cs` | События: разблокировка и смена роли → сообщение пользователю; `SettingsChanged` → перепланировка проверки Epic |
| `Excel/ExcelContracts.cs` | Порт `IExcelService`, лимиты (5 МБ, 5000 строк), названия колонок, строки импорта/экспорта, отчёт |
| `Excel/EpicStoreLink.cs` | Slug из ссылки на Epic Games Store |
| `Excel/ExcelHandlers.cs` | Шаблон и экспорт в чат, импорт с сопоставлением (slug → название) и отчётом |
| `AppInfo.cs` | Версия приложения и время старта процесса для статуса бота |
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
| `Persistence/MiniAppQueries.cs` | `IMiniAppQueries`: идентичность по Telegram id, списки коллекции/игнора, каталог с пагинацией (AsNoTracking-проекции) |
| `Persistence/AdminQueries.cs` | `IAdminQueries`: пользователи со счётчиками игр, счётчики для статуса, последняя проверка и последние ошибки |
| `Excel/ClosedXmlExcelService.cs` | `IExcelService` на ClosedXML: шаблон (выпадающий статус, лист-инструкция), чтение по заголовкам, экспорт |
| `Telegram/TelegramInitData.cs` | Проверка `initData` Mini App: HMAC-SHA256 по токену, `auth_date`, пользователь; `Sign` — для тестов |
| `Telegram/MiniAppOptions.cs` | Секция `MiniApp` (`Url`): адрес фронта, origin для CORS |
| `Epic/EpicPromotionsParser.cs`, `EpicGamesClient.cs` | Разбор ответа Epic (чистая функция) и HTTP-клиент |
| `Telegram/TelegramUpdateMapper.cs` | Апдейт Telegram → команда (только личные чаты) |
| `Telegram/TelegramPollingService.cs` | Long polling (снимает старый webhook, ставит кнопку меню Mini App), обработка апдейта в своём scope |
| `Telegram/TelegramBotMessenger.cs` | `IBotMessenger` через Telegram (фото с запасным текстом, 403 → `RecipientUnavailableException`); `DisabledBotMessenger` без токена |
| `Scheduling/Jobs.cs` | Quartz: `EpicCheckJob`, `CleanupJob` (журнал проверок старше 30 дней), `JobScheduler` (постановка задач при старте) |
| `Scheduling/EpicCheckScheduler.cs` | `QuartzEpicCheckScheduler` (`IEpicCheckScheduler`): следующая проверка, ручной запуск, перепланировка без перезапуска; `DisabledEpicCheckScheduler` при `Scheduler:Enabled=false` |
| `DependencyInjection.cs` | `AddInfrastructure()`; флаги: токен бота, `Scheduler:Enabled` |

## src/EpicFreeGamesBot.Host

`Program.cs` — Serilog, `AddApplication`, `AddInfrastructure`, `AddMiniApp`, `AddMediator` (scoped, обработчики из Application), CORS → аутентификация → авторизация, `/health/live`, `/health/ready`, `/api`, `/api/admin`. `Dockerfile`.

| Путь | Что это |
|---|---|
| `MiniApp/TelegramInitDataAuthentication.cs` | `AuthenticationHandler` для `Authorization: tma …`, claims (id, роль, статус), `MiniAppClaims` |
| `MiniApp/MiniAppSetup.cs` | `AddMiniApp`: схема аутентификации, политики `User`/`Admin`/`Owner`, CORS, JSON-перечисления строками |
| `MiniApp/MiniAppEndpoints.cs` | `MapMiniAppApi`: эндпоинты `/api`, валидация параметров, фильтр режима обслуживания |
| `MiniApp/ExcelEndpoints.cs` | Часть `MiniAppEndpoints`: `/api/excel/template`, `/export`, `/import` (multipart, лимит размера) |
| `MiniApp/AdminEndpoints.cs` | `MapAdminApi`: эндпоинты `/api/admin` (политики `Admin`/`Owner`), коды 400/403/404/409 |

## tests/

| Проект | Что проверяет |
|---|---|
| `UnitTests` (128) | Excel: ссылки Epic, статусы, `Game.FromImport`, чтение и запись .xlsx (`ClosedXmlExcelService`). Также: SeedWork; домен (пользователь, игры, раздачи, нормализация; правила админки — переходы статусов, роли, настройки); разбор Epic на реальном ответе `Epic/Fixtures/free-games-2026-12-02.json` и синтетических случаях; `CallbackData`, кнопки, формат сообщения; код `/claim`; разбор апдейтов Telegram; проверка `initData` (подделка, просрочка, чужой токен, сверка с эталонным алгоритмом); перепланировка проверки Epic на Quartz |
| `IntegrationTests` (18) | Excel (`ExcelApiTests`): импорт с отчётом, повторный импорт без дублей, без перезаписи, связь с будущей раздачей; шаблон и экспорт в чат; отказы (не .xlsx, нет колонки, > 5 МБ, нет доступа). Также: Health-эндпоинты; сценарии на настоящем PostgreSQL (Testcontainers) с фейками Telegram и Epic: `/claim` → заявка → одобрение → кнопки → `/free`; рассылка ровно один раз с учётом игнора; алерт на 3-й ошибке Epic и восстановление. API Mini App по HTTP (`MiniAppApiTests`): 401/403, согласованность статусов с кнопками в чате и `/free`, каталог, уведомления, валидация, режим обслуживания, CORS. API админки (`AdminApiTests`): права Admin/Owner, заявки и статусы с сообщениями пользователю, роли, статус бота, «Проверить сейчас», настройки и перепланировка. `MiniAppScenario` — общий сценарий и HTTP-помощники. `TestApp` задаёт фейковый токен (им подписывается `initData`), убирает long polling и подменяет планировщик записывающим фейком |
