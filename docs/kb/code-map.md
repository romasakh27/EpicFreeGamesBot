# Карта кода

Статусы: **[работает]** используется в рантайме · **[заготовка]** есть, но не используется/без логики · **[мусор]** остаток шаблона/лишнее.

## Корень

| Путь | Статус | Что это |
|---|---|---|
| `EpicFreeGamesBot.sln` | работает | 2 проекта + Solution Items (compose.yaml) |
| `compose.yaml` | работает | api + ngrok; есть незакоммиченные правки (см. architecture.md) |
| `ngrok.yml` | ? | Конфиг ngrok, в git, есть незакоммиченные правки. **Не открывался** (sensitive-files.md) |
| `.env` | — | Переменные окружения для compose. **Не открывался**, в `.gitignore` |
| `.dockerignore` | работает | Стандартный шаблон; исключает `.env`, `.git`, `bin/obj` и т.д. |
| `.gitignore` | работает | Шаблон `dotnet new gitignore` + `ProjectPlan.txt` и `.env` в начале. `.idea/` игнорируется |
| `docs/DESIGN.md` | документ | **Целевой дизайн v2** (2026-12-01, по итогам гриллинга) |
| `docs/archive/DESIGN-v1.md` | архив | Первый замысел, неактуален (до 2026-12-01 лежал в `docs/DESIGN.md`) |
| `.idea/` | IDE | Настройки Rider, не в git. Секретов нет. Пути указывают на `D:/MyProjects/...` — проект переезжал с диска D |

## EpicFreeGamesBot.API

| Путь | Статус | Что это |
|---|---|---|
| `Program.cs` | работает | Хост, Swagger, CORS, контроллеры |
| `Extentions/ServiceExtensions.cs` | работает | `AddApiServices`: CORS, `ITelegramBotClient`, HttpClient `EpicGamesApi`. Папка/namespace с опечаткой «Extentions» |
| `Controllers/TelegramController.cs` | работает (прототип) | Вся бизнес-логика: webhook, запрос в Epic, парсинг JSON, отправка фото. Стр. 76–111 — закомментированная старая версия маппинга |
| `Models/GameDTO.cs` | работает | DTO игры: Title, TallImageUrl, PageSlug, DiscountPrice, StartDate, EndDate |
| `Models/TelegramConstant.cs` | работает | Options-класс для секции `TelegramConstant` (BotToken) |
| `Properties/launchSettings.json` | работает | Профиль `http`, порт 5010 |
| `Dockerfile` | работает | Шаблон VS/Rider |
| `EpicFreeGamesBot.API.http` | мусор | Запрос к `/weatherforecast/` — контроллер удалён ещё в ноябре 2025 |
| `appsettings.json`, `appsettings.Development.json` | ? | В git. **Не открывались** (sensitive-files.md) |
| `EpicFreeGamesBot.API.csproj` | работает | Пакеты: Telegram.Bot 22.7.6-dev.5, Swashbuckle.AspNetCore 9.0.6, AspNetCore.SwaggerUI.Themes 2.0.0. Линкует `..\.dockerignore` |

## EpicFreeGamesBot.Domain

| Путь | Статус | Что это |
|---|---|---|
| `SeedWork/Entity.cs` | заготовка | База сущности: `Guid Id` (по умолчанию `Guid.NewGuid()`), равенство по Id, список доменных событий |
| `SeedWork/ValueObject.cs` | заготовка | База VO: равенство по `GetEqualityComponents()` |
| `SeedWork/Enumeration.cs` | заготовка | «Smart enum» (Id+Name, `GetAll/FromId/FromName` через рефлексию) |
| `SeedWork/IDomainEvent.cs`, `DomainEventBase.cs` | заготовка | Событие с `OccuredOn` (опечатка, правильно Occurred). Ни одного события не объявлено |
| `UserAggregate/User.cs` | заготовка | Name, `TelegramInfo`, `UserRole`, `UserStatus`, `DialogState`, даты, коллекция `UserGame`. Публичный пустой ctor + приватный с параметрами; фабрика `Register` закомментирована и недописана (стр. 42–54) |
| `UserAggregate/Game.cs` | заготовка | Title, ImageUrl, PageSlug, CreatedAt. Конструкторы как у User, фабрики нет |
| `UserAggregate/UserGame.cs` | заготовка | Связка User–Game + `OrderNumber` (номер в коллекции). Наследует `Entity` → имеет собственный Id |
| `UserAggregate/ValueObjects/TelegramInfo.cs` | заготовка | ChatId (>0) + UserName |
| `UserAggregate/ValueObjects/DialogState.cs` | заготовка | CurrentCommand / CurrentStep / TempData — состояние многошагового диалога |
| `UserAggregate/ValueObjects/UserRole.cs` | заготовка | Admin=1, User=2 |
| `UserAggregate/ValueObjects/UserStatus.cs` | заготовка | Pending=1, Approved=2, Rejected=3, Deleted=4 |
| `UserAggregate/Interfaces/I*Repository.cs` | заготовка | Три пустых интерфейса |
| `UserAggregate/Events/` | заготовка | Пустая папка (объявлена в csproj) |

Замечание: `Game` лежит в `UserAggregate`, хотя по смыслу это отдельный агрегат/справочник (у него свой репозиторий).

## Чего нет

Тестов, README, CI, миграций, БД, `Application`/`Infrastructure`-проектов, обработки команд, фоновых задач, логирования (кроме дефолтного).
