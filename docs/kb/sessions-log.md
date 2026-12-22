# Журнал сессий

Новые записи — сверху. Кратко: дата, что сделано, что выяснилось, что изменено в репозитории.

## 2026-12-19 — выкладка на сервер через self-hosted runner (ветка `feature/runner-deploy`)

- Владелец отклонил Tailscale+SSH и выбрал self-hosted runner, как в ScreenshotCatalog, но с защитой публичного репозитория. Таймер на сервере убран.
- В `ci.yml` добавлены задачи `lint` (shellcheck, actionlint, `deploy/check-workflows.py`, `deploy/lint-repo.sh`, тесты скриптов) и «Выкладка на сервер» (`runner-deploy.sh` → `update.sh sha-<7>`). Выкладывается только последний коммит `main`.
- `update.sh`: бэкап при запущенной db, проверка готовности, откат без перетегирования, коды 0/1/2/64/75, очистка только образов бота.
- Выяснилось: для PR из форков защищает только ручное одобрение запуска workflow (workflow берётся из PR), это прямо написано в `deployment.md` и решении 43.
- Новые `.sh` нужно добавить в git с режимом 100755, иначе упадёт `lint`.

## 2026-12-03 — счётчик игр в «Статусе бота»

- Владелец заметил «Игр в справочнике: 7» при 3 раздачах: 4 игры создал его тестовый импорт Excel. Решение владельца: в статусе показывать только то, что есть в системе, без личных импортов.
- `AdminQueries.GetCountsAsync`: считаются только игры, у которых была раздача; подпись — «Игр в каталоге раздач». Тест `AdminApiTests` проверяет, что импортированная игра не входит в счётчик. Ветка `fix-status-games-count`.
- Обе ветки (`fix-status-games-count`, `server-cicd`) влиты в `main` по решению владельца. CI (включая `publish`) и Pages зелёные;
  образ `ghcr.io/romasakh27/epic-free-games-bot` (`latest`, `sha-1d41caa`) скачивается анонимно — пакет уже публичный.
- Выяснилось: машина Podman на домашнем ПК была остановлена (после перезагрузки или сна Windows она сама не стартует) — бот не работал.
  Запущена `podman machine start`, стек поднят заново `podman compose --profile tunnel up -d --build`. Сервис `backup` до этого
  на домашнем ПК не был запущен вовсе — теперь работает.

## 2026-12-03 — подготовка CI/CD на локальный сервер

- Ветка `server-cicd`. Решение 42 в DESIGN: pull-модель — CI публикует образ в GHCR, сервер забирает его таймером systemd. Self-hosted runner отвергнут (публичный репозиторий).
- CI: job `publish` (только `main`, после `dotnet`/`web`/`compose`) — `ghcr.io/romasakh27/epic-free-games-bot:{latest,sha-…}`; проверка `deploy/` (compose config, shellcheck) в job `compose`.
- `deploy/`: `compose.yaml` (образ из GHCR, ngrok всегда включён, порт БД закрыт), `.env.example`, `update.sh` (бэкап → обновление → `/health/ready` → откат, `state/failed-image`), `install-systemd.sh`, юниты таймера. `.gitattributes`: `*.sh` — LF.
- Dockerfile: `SOURCE_REVISION` → версия `1.0.0+<коммит>` в «Статусе бота» (проверено сборкой образа локально). shellcheck чистый (через контейнер `koalaman/shellcheck`).
- Документ `deployment.md`: первая установка, перенос данных с домашнего ПК, выкатка, откат, проблемы. Сервер не настроен; на нём **[не проверено]**.
- После вливания в `main` владельцу нужно сделать пакет GHCR публичным (иначе сервер не скачает образ без логина).

## 2026-12-03 — этап 4: Excel (домашний ПК)

- Ветка `stage-4-excel`. ClosedXML 0.105.1. Домен: `Game.FromImport`, `AttachSlug`; `IGameRepository.GetAllAsync`.
- Application: порт `IExcelService`, `EpicStoreLink` (slug из ссылки), сценарии шаблона, экспорта и импорта (`Excel/*`); `IBotMessenger.SendDocumentAsync`.
- Infrastructure: `ClosedXmlExcelService`. Host: `/api/excel/*` (импорт — multipart с лимитом 5 МБ). Фронт: раздел «Excel» в «Профиле».
- Тесты: 146 (128 юнит + 18 интеграционных), все зелёные. Решения 39–41 в DESIGN.
- Выяснилось: в рабочей копии часть файлов с CRLF (`core.autocrlf`), поэтому многострочные замены через `perl`/`sed` молча не срабатывают — править через Edit или сначала проверять результат.
- Контейнер `app` пересобран. Интервал проверки Epic на домашнем стенде — 15 мин (остался после проверки этапа 3).
- По решению владельца влито в `main` (`e47c1b6`), CI и Pages зелёные. **Владелец проверил Excel в Telegram: «вроде всё работает». Этап 4 закрыт — все этапы DESIGN §12 выполнены.**
  Выпадающий список статуса в шаблоне стоит на C2:C5001; Excel показывает стрелку только у выделенной ячейки (владелец сначала принял это за ошибку).

## 2026-12-03 — этап 3: админ-панель (домашний ПК)

- Ветка `stage-3-admin-panel`. Домен: `User.ChangeStatus`/`ChangeRole` с правилами §6.2 (`UserChangeResult`), события `UserUnblocked`, `UserRoleChanged`; `BotSettings.Validate`/`Update` → `SettingsChanged`.
- Application: сценарии админки (`Admin/*`), порт `IEpicCheckScheduler`, `AppInfo`; обработчики: разблокировка и смена роли → сообщение пользователю, `SettingsChanged` → перепланировка.
- Infrastructure: `AdminQueries`, `QuartzEpicCheckScheduler` (Quartz 4: `NextFireTimeUtc`/`PreviousFireTimeUtc` — свойства, а не методы; выполняющиеся задачи — `QueryFireInstances`), `JobScheduler` ставит задачи только при старте.
- Host: `/api/admin/*`, в CORS добавлен POST; `/api/me` отдаёт `id`. Фронт: вкладка «Админка» (Заявки, Люди, Статус, Настройки), подтверждение опасных действий через `showPopup`.
- Тесты: 120 (105 юнит + 15 интеграционных), все зелёные; общий сценарий API-тестов вынесен в `MiniAppScenario`. Фронт: lint и build проходят. Решения 35–38 в DESIGN.
- Контейнер `app` пересобран с новым бэкендом; через туннель: `/api/admin/status` без авторизации → 401, preflight POST с origin Pages → 204. Фронт админки появится на Pages после вливания в `main`.
- По решению владельца ветка влита в `main` (`2bbd673`) до ручной проверки — Pages публикует только из `main`; CI и Pages зелёные.
- **Владелец проверил админ-панель в Telegram: «всё работает». Этап 3 закрыт.** Следующий — этап 4 (Excel). Перевыпуск секретов (токен бота, authtoken ngrok, пароль PostgreSQL) по-прежнему за владельцем.

## 2026-12-03 — этап 2: Mini App (домашний ПК)

- Развёрнут домашний ПК: поставлен .NET SDK 10.0.404 (был только 9), впервые запущена машина Podman; TLS-расшифровки нет, `xunit.analyzers` скачивается. Подробности — issues.md, «Среда: домашний ПК». Базовые 69 тестов прошли до изменений.
- Ветка `stage-2-mini-app`. Бэкенд: проверка `initData` (`TelegramInitData`), схема аутентификации `tma`, политики User/Admin/Owner, CORS по `MiniApp:Url`, эндпоинты `/api/me`, `/api/me/notifications`, `/api/my/games`, `/api/giveaways`, режим обслуживания для API, кнопка меню бота при старте, подсказка про Mini App в `/start` и `/help`.
- Фронт `web/`: React 19 + Vite 8 + `@telegram-apps/sdk-react` 3; вкладки Коллекция / Игнор / Раздачи / Профиль. Публикация — `pages.yml`, в CI добавлена задача линта и сборки фронта; `MiniApp__Url` в compose.
- Тесты: 93 (82 юнит + 11 интеграционных), все зелёные. Фронт: lint и build проходят. Решения 32–34 в DESIGN.
- Владелец дал Claude доступ к `.env` и user-secrets **на домашнем ПК** (с условием потом перевыпустить секреты — напоминание за Claude). Заполнены `MINIAPP_URL`, user-secrets; весь стек запущен в контейнерах (`podman compose --profile tunnel up -d --build app ngrok`). Схема `dotnet run` + ngrok в контейнере не работает (Kestrel на localhost). Туннель и CORS-preflight через ngrok проверены. Владелец заново стал Owner через `/claim` (база на домашнем ПК новая). Владелец включил Pages (GitHub Actions) и добавил `API_BASE_URL`.
- По решению владельца ветка влита в `main` до ручной проверки: Pages публикует только из `main`. Первая публикация упала: владелец завёл `API_BASE_URL` как секрет, а не переменную — `pages.yml` теперь принимает оба варианта. CI и Pages зелёные.
- **Владелец проверил Mini App в Telegram: «всё работает». Этап 2 закрыт.** Осталось: владелец перевыпускает секреты (токен бота, authtoken ngrok, пароль PostgreSQL), после чего обновить `.env` и user-secrets на домашнем ПК.
- Уроки: без `gh` GitHub API без авторизации даёт 60 запросов в час — опрашивать редко (раз в несколько минут), сайт Pages проверять напрямую.

## 2026-12-02 — подготовка к переезду на домашний ПК

- Проверка среды для этапа 2 на рабочем ПК: npm работает только с `NODE_OPTIONS=--use-system-ca`; агент ngrok не подключается (Palo Alto расшифровывает TLS — `x509: certificate signed by unknown authority`).
- Решение владельца: этап 2 и дальнейшая работа — с домашнего ПК.
- Подготовлено: сервис `ngrok` в `compose.yaml` (профиль `tunnel`, `NGROK_DOMAIN`, `NGROK_UPSTREAM`), переменные в `.env.example`, `docs/kb/handoff.md` (развёртывание, перенос секретов и данных, ТЗ этапа 2), пометки «рабочий ПК» в KB.
- Влито в `main` без кода этапа 2: ветку `stage-2-mini-app` создать заново на домашнем ПК.

## 2026-12-02 — этап 1: ядро бота

- PR #1 (этап 0) влит, CI зелёный. Ветка `stage-1-core`.
- Реализовано по DESIGN §12, этап 1: домен (User/Game/Giveaway/BotSettings), EF + миграция `InitialCreate` (snake_case), Mediator-команды с `AccessGateBehavior`, long polling, `/start`/`/help`/`/free`/`/claim`, кнопки «В коллекцию / Игнорировать / Отменить», одобрение заявок кнопками, проверка Epic (Quartz 4) с рассылкой ровно один раз, алерты, чистка журнала, бэкап-сервис в compose.
- Тесты: 64 юнит + 5 интеграционных (Testcontainers через Podman), все зелёные. Локальный прогон приложения с реальным Epic: миграции, настройки, код `/claim`, первая проверка запомнила 2 раздачи без рассылки.
- Решения 28–31 в DESIGN (бэкап-сервис, выключатели бота и планировщика, упрощение кнопок модерации, версии библиотек).
- Владелец проверил бота вручную в Telegram: «всё работает». PR не делаем: ветка влита в `main` напрямую, с push (решение владельца на будущее).

## 2026-12-02 — этап 0: каркас

- Ветка `stage-0-skeleton`. Удалены прототип (`EpicFreeGamesBot.API`, старый `Domain`, `.sln`), создана структура `src/` и `tests/` на .NET 10 (`.slnx`, `global.json`, `Directory.*.props`).
- SeedWork перенесён с исправлениями. Добавлены пустой `AppDbContext` + Npgsql, Serilog, `/health/live` и `/health/ready`, Dockerfile, compose (app + PostgreSQL 18), `.env.example`, CI.
- Тесты: 16 юнит + 2 интеграционных. Локально 17 проходят, 1 пропущен (нет Docker); при `CI=true` без Docker тест падает (проверено).
- Выяснилось: в сети владельца блокируется скачивание `xunit.analyzers`; `curl` из Git Bash не работает с TLS; Docker не установлен. Подробности — issues.md.
- Не проверено локально (проверит CI): сборка образа, запуск compose, интеграционный тест с БД, синтаксис YAML.
- Решения владельца: этапы вливаются через PR; пока всё запускается локально, на сервер не выкладываем. В `.env` добавлены `POSTGRES_*`.
- Podman: проброс Docker API не поднимался из-за устаревшего `%TEMP%\podman\podman-machine-default-api.sock` (с 12.11). Файл удалён, API работает; локально проходят все 18 тестов, включая Testcontainers. `podman compose config` подтвердил синтаксис compose.
- Сборка образа локально падает: сеть расшифровывает TLS (Palo Alto, корень `CN=PALOALTO`), контейнер этому корню не доверяет. Решение владельца: сертификат не добавляем. Локально база запускается в Podman (`db` открыт на `127.0.0.1:5433`), приложение — `dotnet run`. База поднята и проверена (healthy, порт доступен).

## 2026-12-02 — дизайн одобрен, первый коммит KB

- `docs/DESIGN.md` v2 одобрен. Решения 21–23 добавлены в журнал: GitHub Pages, стабильный Telegram.Bot, `ngrok.yml` вне git.
- `.gitignore`: добавлены `ngrok.yml`, `.env.*` (кроме `.env.example`), `backups/`, `web/dist/`, `.vscode/`. `ngrok.yml` снят с учёта (`git rm --cached`), файл остался на диске.
- Закоммичены база знаний, новый дизайн, архив старого дизайна, правки `.gitignore` и `compose.yaml`. На GitHub не отправлялось.
- Следующий шаг по DESIGN — этап 0 (каркас), ждёт задания владельца.

## 2026-12-01 — ответы владельца, старт нового дизайна

- Ответы владельца перенесены в open-questions.md (раздел «Отвечено») и overview.md (раздел «Ограничения»).
- Ключевое: прод на локальном сервере без белого IP и домена; нужна админка; старый DESIGN.md заменяется новым, составленным через гриллинг; DDD остаётся ориентиром.
- Проведён гриллинг (6 раундов). Итог — новый `docs/DESIGN.md` v2, старый перенесён в `docs/archive/DESIGN-v1.md`. KB обновлена ссылками.
- Код и конфиги не менялись. Документ ждёт одобрения владельца (open-questions №1).

## 2026-12-01 — первичное изучение проекта

- Прочитаны все файлы проекта (код, csproj, sln, Dockerfile, compose, .dockerignore, .gitignore, launchSettings, .http, DESIGN.md, `.idea`), а также вся git-история (34 коммита, одна ветка `main`, без stash).
- Не открывались: `.env`, `appsettings.json`, `appsettings.Development.json`, `ngrok.yml` (см. sensitive-files.md).
- `dotnet build` проходит: 0 ошибок, 12 предупреждений. Приложение не запускалось.
- Создана KB: `CLAUDE.md` и `docs/kb/*`. Код и конфиги не менялись.
- Главные выводы: работает только прототип webhook в `TelegramController`; Domain — заготовка, не подключённая к API; слоёв Application и Infrastructure нет. Список проблем — в issues.md, вопросы — в open-questions.md.
