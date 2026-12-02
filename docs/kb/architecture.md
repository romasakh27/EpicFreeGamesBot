# Архитектура (фактическая)

## Состав решения

```
EpicFreeGamesBot.sln
├─ EpicFreeGamesBot.API      (Microsoft.NET.Sdk.Web, net9.0)  — webhook-приложение
├─ EpicFreeGamesBot.Domain   (Microsoft.NET.Sdk, net9.0)      — DDD-домен, НЕ подключён к API
└─ Solution Items: compose.yaml
```

Зависимостей между проектами нет (`ProjectReference` отсутствует). Тестовых проектов нет.

## Поток обработки (как сейчас)

```
Telegram ──HTTPS──> ngrok ──HTTP──> контейнер api:8080 ──> POST /api/webhook
                                                          TelegramController.Post(Update)
  1. update.Message == null → 400 BadRequest
  2. SendMessage: "Привет {FirstName}. Добро пожаловать в бота!"
  3. GET https://store-site-backend-static-ipv4.ak.epicgames.com/freeGamesPromotions?locale=ru&country=UZ&allowCountries=UZ
  4. фильтр: price.totalPrice.discountPrice == 0
  5. для каждой игры: собрать GameDTO (title, OfferImageTall, pageSlug, даты в Asia/Tashkent)
  6. SendPhoto(картинка, HTML-подпись с Title/PageSlug/DiscountPrice/StartDate/EndDate)
  7. 200 OK
```

Работа идёт синхронно внутри webhook-запроса. Любое сообщение (не только `/start`) запускает весь сценарий.
Регистрация webhook в Telegram (`setWebhook`) в коде **не делается** — видимо, вручную или через ngrok-домен **[не проверено]**.

## Конфигурация приложения (только имена, без значений)

| Ключ | Где читается | Назначение |
|---|---|---|
| `TelegramConstant:BotToken` (env: `TelegramConstant__BotToken`) | `Extentions/ServiceExtensions.cs:36` | Токен бота; если пуст — приложение падает на старте |

Секция биндится в класс `Models/TelegramConstant.cs`. Других ключей код не читает.
`UserSecretsId` в csproj нет → user-secrets не используются; локально токен, видимо, берётся из `appsettings*.json` или переменных окружения **[не проверено, файлы не открывались]**.

## DI / middleware (`Program.cs`, `ServiceExtensions.cs`)

- `AddApiServices`: CORS default policy AllowAny*, singleton `ITelegramBotClient`, именованный HttpClient `"EpicGamesApi"` (BaseAddress = Epic backend, timeout 10 c).
- Pipeline: Swagger + SwaggerUI (тёмная тема) **во всех окружениях** → HttpsRedirection → CORS → Authorization → Controllers.
- Настройка JSON для Telegram.Bot (`services.ConfigureTelegramBot<...>()`) **не вызывается** — см. `issues.md`.

## Запуск

- Локально: `launchSettings.json`, профиль `http` → `http://localhost:5010`, `ASPNETCORE_ENVIRONMENT=Development`.
- Rider: есть run-конфигурации «EpicFreeGamesBot.API: http» и Docker (в `.idea`, она в `.gitignore`).
- Docker: `EpicFreeGamesBot.API/Dockerfile` — стандартный многоэтапный шаблон VS/Rider (aspnet:9.0 / sdk:9.0), порт 8080, `USER $APP_UID`. Restore копирует только API csproj (Domain пока не нужен).

## Docker Compose (`compose.yaml`)

| Сервис | Образ | Порты | Заметки |
|---|---|---|---|
| `epicfreegamesbot.api` | собирается из Dockerfile, имя `${DOCKER_REGISTRY-}epic_free_games_bot.api`, контейнер `epic_free_games_bot` | 8080:8080 | `restart: always`; токен из переменной окружения (`${...}`) |
| `ngrok` | `ngrok/ngrok:latest` | 4040:4040 (инспектор) | `start --all --config /etc/ngrok.yml`; монтирует `./ngrok.yml`; переменные `NGROK_AUTHTOKEN`, `NGROK_APIKEY` из окружения |

Сеть `epic_free_games_bot_network` (bridge). В закоммиченной версии сервисы также подключались к внешней сети
`localnginx_default` (локальный nginx в другом compose-проекте); в рабочем дереве это **закомментировано и не закоммичено**.

Значения переменных для compose, судя по всему, лежат в корневом `.env` (в `.gitignore`, не открывался).

## Целевая архитектура

Подробно — в [`docs/DESIGN.md`](../DESIGN.md) (v2), раздел 7. Кратко:
- `src/`: Domain ← Application ← Infrastructure ← Host, плюс `tests/` и `web/` (React Mini App);
- long polling; Quartz; Mediator (MIT); PostgreSQL + EF Core;
- Mini App: фронт на GitHub Pages, API через бесплатный ngrok-домен, авторизация через `initData`.

Текущий webhook-контроллер, Swagger, CORS AllowAny и ngrok-конфиг с `--all` при переходе удаляются (DESIGN, раздел 13).
