# Передача работы на другую машину (домашний ПК)

Документ для агента (Claude) и владельца на **новой машине**. Составлен 2026-12-02 на рабочем ПК владельца.
Память Claude с рабочего ПК на новую машину **не переносится** — всё нужное записано в репозитории:
`CLAUDE.md`, `docs/DESIGN.md`, `docs/kb/*`. Если что-то здесь расходится с кодом — верь коду и поправь KB.

## 1. Как войти в контекст

1. `CLAUDE.md` — правила (секреты не читать, всё по-русски, порядок работы по этапам).
2. Этот файл — состояние и что делать дальше.
3. `docs/DESIGN.md` — целевой дизайн (одобрен), журнал решений в конце.
4. `docs/kb/overview.md` → `architecture.md` → `code-map.md` → `issues.md` → `open-questions.md`.

## 2. Состояние на 2026-12-03

| Что | Состояние |
|---|---|
| Этап 0 — каркас | Готов, в `main` |
| Этап 1 — ядро бота | Готов, в `main`, проверен владельцем вживую в Telegram |
| Этап 2 — Mini App | Готов, в `main`, проверен владельцем в Telegram 2026-12-03. 93 теста, CI и Pages зелёные. Работает на домашнем ПК: весь стек в контейнерах + ngrok |
| Этап 3 — админ-панель | Готов, в `main`, проверен владельцем в Telegram 2026-12-03. 120 тестов, CI и Pages зелёные (§4a) |
| Этап 4 — Excel | Готов, в `main`, проверен владельцем 2026-12-03. 146 тестов, CI и Pages зелёные (§4b). Все этапы DESIGN §12 выполнены |

Домашний ПК развёрнут 2026-12-03 (особенности — `issues.md`, «Среда: домашний ПК»): поставлен .NET SDK 10, Podman работает,
TLS-расшифровки нет. user-secrets и данные БД владелец переносит сам (§3.3, §3.5).

Почему этап 2 переехал: сеть рабочего ПК расшифровывает TLS (Palo Alto), и агент ngrok там не подключается
(`x509: certificate signed by unknown authority`). Mini App нужен публичный HTTPS для API — дома этой проблемы быть не должно.

## 3. Чек-лист развёртывания на новой машине

### 3.1 Инструменты
- Git; .NET SDK **10.0.x** (закреплён в `global.json`; пререлизы .NET 11 не подхватываются); Node.js 24 LTS + npm (для `web/`).
- Контейнеры: Docker Desktop **или** Podman. Нужны для `compose` и интеграционных тестов (Testcontainers).
- `git clone https://github.com/romasakh27/EpicFreeGamesBot.git`, затем `dotnet tool restore` (ставит `dotnet-ef` из `dotnet-tools.json`).

### 3.2 Проверка сборки
```
dotnet build EpicFreeGamesBot.slnx
dotnet test --solution EpicFreeGamesBot.slnx
```
Ожидается: 0 предупреждений, 93 теста (после этапа 2; в `main` до вливания — 69), 0 пропущенных. Интеграционный тест **пропускается**, если не найден Docker API; при `CI=true` — падает.

### 3.3 Секреты — переносит владелец вручную, не через git
- `.env` в корне по шаблону `.env.example`: `POSTGRES_*`, `TELEGRAM_BOT_TOKEN`, `NGROK_AUTHTOKEN`, `NGROK_DOMAIN`, `NGROK_UPSTREAM`, `MINIAPP_URL`.
  Значения есть в `.env` на рабочем ПК / в менеджере паролей. Claude `.env` **не открывает**.
- user-secrets проекта Host (для `dotnet run`):
  ```
  dotnet user-secrets set "ConnectionStrings:Postgres" "Host=127.0.0.1;Port=5433;Database=<POSTGRES_DB>;Username=<POSTGRES_USER>;Password=<POSTGRES_PASSWORD>" --project src/EpicFreeGamesBot.Host
  dotnet user-secrets set "Telegram:BotToken" "<токен>" --project src/EpicFreeGamesBot.Host
  ```

### 3.4 Важно: бот может работать только в одном месте
Long polling с одним токеном допускает **один** работающий экземпляр (иначе Telegram отвечает 409 Conflict).
Перед запуском дома остановить бота на рабочем ПК (процесс `dotnet run` / IDE). Контейнеры `db` и `backup` на рабочем ПК боту не мешают,
но их можно остановить: `podman compose stop`.

### 3.5 Данные
- База дома будет пустой: при первом старте в логе появится `/claim <код>` — отправить боту, чтобы снова стать Owner.
  Друзей нужно будет одобрить заново (они просто снова пишут `/start`).
- Либо перенести данные: скопировать свежий дамп из `backups/` рабочего ПК (не через git) и восстановить
  (команда — `architecture.md`, «Бэкап и восстановление»).
- Справочник раздач заполнится сам при первой проверке Epic.

### 3.6 Запуск
```
docker compose up -d db          # или podman compose up -d db  — PostgreSQL на 127.0.0.1:5433
dotnet run --project src/EpicFreeGamesBot.Host   # http://localhost:5010/health/ready → Healthy
```
Если дома нет TLS-расшифровки, работает и полный стек в контейнерах: `docker compose up -d --build`
(тогда user-secrets не нужны — всё из `.env`).

### 3.7 Особенности рабочего ПК, которые дома не нужны (проверено 2026-12-03 — см. `issues.md`, «Среда: домашний ПК»)
См. `issues.md` №0–3. Проверить дома и обновить KB:
- Нет ли TLS-расшифровки: `curl -sI https://api.nuget.org/v3/index.json` и `npm view react version` должны работать без флагов.
  (На рабочем ПК npm работал только с `NODE_OPTIONS=--use-system-ca`.)
- Если `xunit.analyzers` скачивается — можно вернуть метапакет `xunit.v3` вместо `xunit.v3.core` + `xunit.v3.assert` (`Directory.Packages.props`, оба тестовых csproj).
- Podman на Windows: если `podman machine start` пишет `win-sshproxy.exe failed to start` — удалить `%TEMP%\podman\podman-machine-default-api.sock` при остановленной машине.

## 4. Этап 2 — техническое задание (DESIGN §4.3, §7.3, §9, §12) — выполнено, оставлено для истории

Цель этапа: Mini App открывается из кнопки меню бота; экраны «Коллекция», «Игнор», «Все раздачи», переключатель уведомлений;
изменения статусов согласованы с кнопками в чате. Админ-панель — этап 3, Excel — этап 4.

### 4.1 Что нужно от владельца (спросить в начале этапа)
1. Домен ngrok: dashboard.ngrok.com → Domains (бесплатный постоянный, вида `xxx.ngrok-free.app`) → в `.env` как `NGROK_DOMAIN`.
2. Включить GitHub Pages: Settings → Pages → Source: **GitHub Actions**.
3. Переменная репозитория для сборки фронта: Settings → Secrets and variables → Actions → Variables → `API_BASE_URL = https://<домен ngrok>`.
4. `MINIAPP_URL = https://romasakh27.github.io/EpicFreeGamesBot/` в `.env` / user-secrets (`MiniApp:Url`).

### 4.2 Бэкенд (Host, Minimal API, префикс `/api`)
- **Конфигурация:** `MiniApp:Url` (env `MiniApp__Url`, в compose из `MINIAPP_URL`). Используется для CORS и кнопки меню.
- **Аутентификация:** заголовок `Authorization: tma <initData>` (DESIGN §7.3). Проверка (Telegram «Validating data received via the Mini App»):
  1. Разобрать `initData` как query string.
  2. `data_check_string` — все пары, кроме `hash`, отсортированные по ключу, в виде `key=value`, через `\n`.
  3. `secret_key = HMAC_SHA256(key = "WebAppData", data = bot_token)`.
  4. Ожидаемый hash = hex(`HMAC_SHA256(key = secret_key, data = data_check_string)`). Сравнивать за постоянное время.
  5. `auth_date` не старше 24 ч.
  6. `user` — JSON, взять `id`.
  7. Найти пользователя по TelegramId. Требовать `Approved`, иначе 403; роль положить в claims.
  - Реализовать как ASP.NET `AuthenticationHandler`; политики `User` / `Admin` / `Owner`.
  - `initData` в логи не писать (DESIGN §10).
- **CORS:** только origin из `MiniApp:Url`. Заголовки: `Authorization`, `Content-Type`, `ngrok-skip-browser-warning`. Методы: GET / PUT / PATCH / DELETE.
- **Эндпоинты этапа 2:**

  | Метод и путь | Назначение |
  |---|---|
  | `GET /api/me` | Имя, роль, `notificationsEnabled` |
  | `PATCH /api/me/notifications` | `{ "enabled": bool }` |
  | `GET /api/my/games?status=collection\|ignored&sort=title\|added&q=` | Список коллекции или игнора: id, title, imageUrl, storeUrl, addedAt, source |
  | `PUT /api/my/games/{gameId}` | `{ "status": "collection\|ignored" }`. Через `User.SetGameStatus`; источник `GameSource.Catalog`, если раньше статуса не было |
  | `DELETE /api/my/games/{gameId}` | Убрать статус (`User.ClearGameStatus`) |
  | `GET /api/giveaways?q=&page=` | Каталог: **только игры, у которых были раздачи** (не из импорта, DESIGN §4.3). Даты раздач, новые сверху, мой статус |

  Для списков удобнее отдельные query-сервисы с проекциями (DESIGN §6.4), а не загрузка агрегатов.
- **Кнопка меню бота:** при старте, если заданы токен и `MiniApp:Url`, — `SetChatMenuButton` с `MenuButtonWebApp` (текст, например, «Коллекция»).
  Можно делать в `TelegramPollingService` перед `ReceiveAsync`.
- **Согласованность с чатом:** источник правды — БД. Кнопки в уже отправленных сообщениях могут устареть.
  Нажатие идемпотентно и перерисовывает кнопки по текущему статусу (так уже работает `GameButtonCommandHandler`).
- **Тесты:**
  - юнит — валидатор `initData` (подписать тестовые данные фейковым токеном в самом тесте; просроченный `auth_date`; подделанный hash);
  - интеграционные — эндпоинты через `WebApplicationFactory` с настоящим PostgreSQL и сгенерированным `initData`
    (основа — `tests/EpicFreeGamesBot.IntegrationTests/TestApp.cs`; токен задать через `UseSetting("Telegram:BotToken", …)`, а `IBotMessenger` подменить, как там).

### 4.3 Фронтенд (`web/`)
- **Стек:** React + TypeScript + Vite (решение DESIGN №4). SDK — `@telegram-apps/sdk-react` (проверить актуальную версию и API). UI — компоненты в стиле Telegram (например, `@telegram-apps/telegram-ui`), тема из `themeParams`.
- **Экраны:** вкладки «Коллекция», «Игнор», «Все раздачи», «Профиль» (переключатель уведомлений). Сортировка по названию или дате, поиск, перенос между списками, удаление.
- **API-клиент:**
  - базовый адрес — `import.meta.env.VITE_API_BASE_URL`;
  - заголовки `Authorization: tma <initDataRaw>` и `ngrok-skip-browser-warning: 1` (иначе бесплатный ngrok отдаст страницу-предупреждение).
- **Vite:** `base: '/EpicFreeGamesBot/'` (Pages проекта).
- **Доступ:** пользователю без доступа (403) показать понятный экран «Нет доступа — напишите боту /start».

### 4.4 Публикация и CI
- **`.github/workflows/pages.yml`:**
  - запуск: push в `main` с изменениями в `web/**` или вручную;
  - шаги: `actions/setup-node` → `npm ci` → `npm run build` с `VITE_API_BASE_URL: ${{ vars.API_BASE_URL }}` → `actions/upload-pages-artifact` → `actions/deploy-pages`;
  - права: `pages: write`, `id-token: write`.
- **`ci.yml`:** добавить задачу сборки `web/` (lint и тесты фронта — по желанию).
- **`compose.yaml`:** сервис `ngrok` уже есть (профиль `tunnel`, `--url=${NGROK_DOMAIN}`, цель `${NGROK_UPSTREAM:-app:8080}`). В `app` добавить `MiniApp__Url: ${MINIAPP_URL:-}`.
  Локальный запуск туннеля: `docker compose --profile tunnel up -d ngrok`. Инспектор запросов — http://127.0.0.1:4040.
- **Не проверено:** сам туннель ngrok (ни разу не поднимался — на рабочем ПК мешал Palo Alto) и тег образа `ngrok/ngrok:3`. На 2026-12-03 по-прежнему не проверено — нужен домен и токен владельца.

### 4.5 Что сделано (2026-12-03) и отличия от ТЗ

Реализовано по §4.2–4.4; подробности — `architecture.md` («API Mini App», «Mini App: фронт, туннель, публикация»).
Отличия и дополнения:
- `@telegram-apps/telegram-ui` не взят (только React 18) — свои компоненты на CSS-переменных темы (DESIGN решение 32).
- Режим обслуживания закрывает и Mini App (503 для всех, кроме Admin/Owner) — DESIGN решение 33.
- `GET /api/me` дополнительно отдаёт `timeZone` (даты на фронте — в часовом поясе бота).
- Неодобренный или неизвестный, но подлинный пользователь получает 403, плохая подпись — 401.
- В `/start` и `/help` добавлена подсказка про кнопку «Коллекция».

### 4.6 Что осталось: настройка и ручная проверка (владелец)

Однократная настройка (§4.1):
1. ngrok: dashboard.ngrok.com → Domains → бесплатный домен; в `.env`: `NGROK_AUTHTOKEN`, `NGROK_DOMAIN`, `NGROK_UPSTREAM` пустой. **Сделано 2026-12-03.**
2. GitHub: Settings → Pages → Source: **GitHub Actions**; Settings → Secrets and variables → Actions → **Variables**: `API_BASE_URL = https://<домен ngrok>`.
3. `.env`: `MINIAPP_URL=https://romasakh27.github.io/EpicFreeGamesBot/`; user-secrets: строка подключения, токен бота и `MiniApp:Url` (`architecture.md`, «Локальный запуск»).
4. Остановить бота на рабочем ПК (§3.4).

Запуск (весь стек в контейнерах): `podman compose --profile tunnel up -d --build app ngrok`
→ `https://<домен>/health/live` отвечает `Healthy`. Фронт публикуется после вливания в `main` (или вручную: Actions → Pages → Run workflow на ветке — потребует разрешить ветку в environment `github-pages`).

Ручная проверка:
- кнопка меню «Коллекция» открывает Mini App, видно профиль и вкладки;
- «В коллекцию» во вкладке «Раздачи» → `/free` показывает игру с «✅ В коллекции» и без кнопок;
- кнопка «Игнорировать» под раздачей в чате → игра во вкладке «Игнор»;
- перенос и удаление в Mini App, поиск, сортировка, переключатель уведомлений;
- второй (неодобренный) аккаунт видит «Нет доступа».

### 4.7 Критерий готовности (DESIGN §12)
- Mini App открывается из меню бота.
- Изменение статуса в Mini App видно в `/free`, а нажатие кнопки в чате — в Mini App.
- Тесты зелёные, CI зелёный.
- Затем — ручная проверка владельцем и слияние в `main` без PR (см. `CLAUDE.md`).

## 4a. Этап 3 — админ-панель (DESIGN §4.4, §7.3, §7.4, §8.2) — выполнено, проверено владельцем 2026-12-03

Сделано (2026-12-03), подробности — `architecture.md`, «API админ-панели», решения 35–38 в DESIGN:
- домен: `User.ChangeStatus`/`ChangeRole` (правила §6.2), `BotSettings.Validate`/`Update` → `SettingsChanged`;
- `/api/admin/*` (политики `Admin`/`Owner`), порт `IEpicCheckScheduler` на Quartz: следующая проверка, «Проверить сейчас», перепланировка;
- фронт: вкладка «Админка» (Заявки, Люди, Статус, Настройки — только Owner), подтверждение опасных действий нативным окном Telegram.

Фронт публикуется на Pages только из `main` — для проверки в Telegram ветку нужно влить (как на этапе 2) или запустить Pages вручную на ветке.

Ручная проверка владельцем:
- вкладка «Админка» видна Owner и Admin, не видна обычному пользователю;
- заявка второго аккаунта видна в «Заявках»; одобрение из панели → пользователю приходит приветствие и текущие раздачи;
- блокировка → бот отвечает «Доступ закрыт», Mini App — «Нет доступа»; разблокировка → «Доступ восстановлен»;
- «Сделать админом» → у второго аккаунта появляется вкладка «Админка», но нет «Настроек»; «Снять админа» → вкладка пропадает;
- «Статус»: время последней и следующей проверки, «Проверить Epic сейчас» → через несколько секунд обновилось время последней проверки;
- **критерий этапа:** в «Настройках» сменить интервал (например, на 30 мин) → в «Статусе» следующая проверка пересчитана без перезапуска;
- режим обслуживания и закрытие приёма заявок действуют сразу.

## 4b. Этап 4 — Excel (DESIGN §4.5) — выполнено, проверено владельцем 2026-12-03

Сделано (2026-12-03), подробности — `architecture.md`, «Excel», решения 39–41 в DESIGN:
- `/api/excel/template`, `/export` (файл в чат), `/import` (отчёт «добавлено / уже было / ошибки по строкам»);
- ClosedXML (`ClosedXmlExcelService`), сопоставление slug → название, `Game.FromImport`;
- фронт: раздел «Excel» во вкладке «Профиль».

Ручная проверка владельцем (**критерий этапа** — реальный файл без потерь, повторный импорт без дублей):
- «Шаблон в чат» → в чате файл с листами «Игры» и «Как заполнить»;
- загрузить **свой реальный файл**: число «добавлено + уже было + ошибок» = числу непустых строк; ошибки понятны;
  если колонки называются иначе, чем «Название» / «Ссылка…» / «Статус», — переименовать заголовки или сказать Claude;
- загрузить тот же файл ещё раз → «добавлено 0», игры не задвоились;
- «Экспорт в чат» → коллекция и игнор одним листом с датами.

## 5. Порядок работы (как договорились с владельцем)

- Ветка на этап → тесты → ручная проверка владельцем → Claude вливает в `main` (`--no-ff`) и делает push, **без PR**.
  После push проверить результат CI через GitHub API (публичный репозиторий).
- Каждая сессия: обновить нужные файлы `docs/kb/` и добавить запись в `sessions-log.md`.
- Секреты не читать и не коммитить; список — `sensitive-files.md`.
