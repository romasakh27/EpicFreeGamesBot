# DESIGN-v1 против реального кода (исторический)

`docs/archive/DESIGN-v1.md` — первый замысел владельца (написан 2025-12-25, дополнялся до 2026-01-10). Здесь — что из него сделано.

> **2026-12-01:** v1 заменён новым [`docs/DESIGN.md`](../DESIGN.md) (v2, по итогам гриллинга). Этот файл остаётся только как справка о прошлом замысле.
> Ниже «DESIGN.md» означает v1.

## Структура решения

| В дизайне | В коде |
|---|---|
| Имена `EpicGamesBot.*` | Реально `EpicFreeGamesBot.*` |
| API: Controllers, Extentions, Program.cs | Есть (+ Models) |
| Application: Commands, Common/Persistence (IAppDbContext, IUnitOfWork), Services, Events, Models | **Нет проекта** |
| Domain: SeedWork, UserAggregate (Events, Interfaces, ValueObjects, сущности) | Есть, без поведения; Events пуст |
| Infrastructure: Jobs, Persistence (Configurations, Migrations, Repositories, AppDbContext, UnitOfWork), Services | **Нет проекта** |

## Стек и паттерны

| В дизайне | Статус |
|---|---|
| Telegram.Bot, Webhook | есть |
| LongPolling | нет (и неясно, нужен ли вместе с webhook) |
| EF Core + Dapper + PostgreSQL | нет; в compose нет сервиса БД |
| Quartz.NET, джобы `CheckCurrentGames`, `OutboxPullMessage` | нет |
| ClosedXML (Excel) | нет |
| DDD | частично (SeedWork + сущности) |
| State Machine (диалоги) | только VO `DialogState` |
| Command, MediatR | нет |
| Domain Events: UserRegistered, UserApproved, UserRejected, GameAddedToLibrary, GameDeletedFromLibrary | инфраструктура событий есть, самих событий нет |

## Доменная модель — расхождения

- В дизайне у `User` плоские поля `CurrentCommand/CurrentStep/TempData`; в коде они вынесены в VO `DialogState` (код новее).
- В дизайне у `UserGame` нет собственного Id; в коде он наследует `Entity` и получает `Guid Id`.
- `TelegramInfo` в дизайне с `private set` и неопечатанным `username`; в коде get-only, `UserName` nullable.
- `UserRole`/`UserStatus` совпадают (в коде — через primary constructor).

## Команды

| Команда (дизайн) | Тип | Статус |
|---|---|---|
| `/start` — регистрация, статус-зависимые ответы, уведомление админов | Message | нет; сейчас любое сообщение → приветствие + список раздач |
| `/help` | Message | нет |
| «Моя коллекция» — пагинация по 3, кнопки | Message | нет |
| `delete_game` — многошаговое удаление по номерам + перенумерация | CallbackQuery | нет |
| `add_game` — кнопка «Добавить в коллекцию» под раздачей | CallbackQuery | нет |
| Админ: «Заявки на одобрение» | Message | нет |
| Админ: `approve` | CallbackQuery | нет |
| Админ: reject | — | **не описан** в дизайне (есть только статус Rejected) |
| Импорт из Excel | Message | нет |
| Экспорт в Excel | Message | нет |

## Состояние самого DESIGN.md

- Раздел 4.2 (админские команды) обрывается после `approve`, затем ~75 пустых строк (стр. 325–399).
- Импорт/Экспорт оказались после админского раздела с номерами 4.1.5/4.1.6 — номер 4.1.5 дублируется с `add_game`.
- Опечатки: «Польвательские», «добавоения», «отправте».
- `IUserGameRepository` упомянут, хотя `UserGame` в DDD обычно меняется через агрегат `User` — вопрос к замыслу.
