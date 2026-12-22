# Развёртывание на сервере (CI/CD)

Подготовлено 2026-12-03, переписано 2026-12-19: вместо таймера systemd — задача «Выкладка на сервер» на self-hosted runner
(как в ScreenshotCatalog), решение 43 в `DESIGN.md`. **Сервер ещё не настроен** — ниже всё для первой установки.
Без сервера проверено только то, что проверяет CI: shellcheck, actionlint, защита workflow, тесты скриптов с заглушками
(`deploy/tests/run.sh`, `deploy/tests/extra-run.sh`). Docker compose, `flock` на сервере и настройки GitHub — **[не проверено]**, это ручной чек-лист ниже.

## Схема

```
git push в main
  └─ GitHub Actions: CI (.github/workflows/ci.yml)
       dotnet, web, compose, lint ─► publish: образ → ghcr.io/romasakh27/epic-free-games-bot:{latest, sha-<7>}
                                       └─► deploy «Выкладка на сервер» (runs-on: [self-hosted, epic-free-games-bot])
                                             runner на сервере сам забирает задачу у GitHub (входящие порты не нужны)
                                             deploy/runner-deploy.sh: только последний коммит main → проверка каталога
                                             → под замком кладёт update.sh и incoming/compose.yaml в каталог выкладки
                                             → update.sh sha-<7>: pull → бэкап базы → пересоздать только app → /health/ready
                                               → не поднялось — откат на прежнюю ссылку образа и прежний compose.yaml
  docker compose (каталог выкладки): app, db, backup, ngrok
```

- **CI** — задачи `dotnet`, `web`, `compose` и `lint` на машинах GitHub на каждый push и PR. `publish` и `deploy` —
  только на push в `main` и только после зелёных предыдущих. Новый прогон отменяет прежний только не в `main`:
  в `main` идущая выкладка всегда доходит до конца.
- **Итог выкладки** виден в Actions: задача красная при коде ≠ 0, в Summary — код и его расшифровка.
- **Выкладывается только последний коммит `main`.** Если `GITHUB_SHA` ≠ текущему `main` (`git ls-remote`),
  задача завершается кодом 64 до любых изменений на сервере. Поэтому re-run старого прогона сервер не откатывает —
  откат на старую версию делается вручную (раздел «Откат»).
- **Фронт** по-прежнему публикуется на GitHub Pages (`pages.yml`), сервер его не касается. Адрес API в Pages
  (`API_BASE_URL`) — домен ngrok; домен тот же, просто агент ngrok переезжает на сервер.

## Файлы

| Путь в репозитории | Что это |
|---|---|
| `.github/workflows/ci.yml` | Задачи `lint` (проверки ниже), `publish` (образ в GHCR) и `deploy` («Выкладка на сервер») |
| `deploy/runner-deploy.sh` | Шаг задачи `deploy`: проверка коммита и каталога, установка `update.sh` и `incoming/compose.yaml` под замком, запуск `update.sh`, Summary |
| `deploy/update.sh` | Установка версии: `update.sh sha-<7>` — pull, бэкап, пересоздание `app`, `/health/ready`, откат, чистка старых образов |
| `deploy/compose.yaml` | Стек сервера: `app` из GHCR (без сборки), `db` (порт наружу не публикуется), `backup`, `ngrok` (включён всегда) |
| `deploy/.env.example` | Шаблон `.env` каталога выкладки: `APP_IMAGE` (берётся только имя без тега) + те же переменные, что дома |
| `deploy/check-workflows.py` | Проверка защиты runner во всех `.github/workflows/*.yml` (раздел «Защита») |
| `deploy/lint-repo.sh` | Режим 100755 у всех `*.sh` в git; поиск похожих на токены, ключи, пароли и email строк в `docs/` и `deploy/` |
| `deploy/actionlint.yaml` | Метка self-hosted runner для actionlint |
| `deploy/tests/run.sh`, `extra-run.sh`, `stub.sh` | Тесты `runner-deploy.sh` и `update.sh` с заглушками docker, curl, git (и flock, если его нет); `extra-run.sh` — дополнительные проверки тестировщика |
| `deploy/tests/check-workflows.sh`, `workflows/` | Тест `check-workflows.py` на примерах допустимых и запрещённых workflow |

**Каталог выкладки** на сервере (по умолчанию `/opt/epic-free-games-bot`, переменная `DEPLOY_DIR`) — отдельно от рабочей
папки runner, репозиторий туда не клонируется:

| Путь | Кто пишет | Что это |
|---|---|---|
| `.env` | владелец, один раз | Секреты и `APP_IMAGE`, `chmod 600`. Выкладка его **никогда** не меняет |
| `update.sh` | выкладка | Копия из коммита (временный файл + `mv`); её же можно запускать вручную |
| `incoming/compose.yaml` | выкладка | Новый `compose.yaml`; `update.sh` принимает его под замком |
| `compose.yaml`, `compose.yaml.prev` | `update.sh` | Текущий и прежний compose-файл (прежний возвращается при откате) |
| `state/current-image` | `update.sh` | `<ссылка> <ID образа>` установленной версии (старый формат — один ID — тоже читается) |
| `state/last-run.log` | `update.sh` | Вывод docker и compose последнего запуска (в лог Actions он не попадает) |
| `state/last-failure.log` | `update.sh` | Логи `app` при неудачной выкладке |
| `state/interrupted`, `state/compose.yaml.failed` | `update.sh` | Отмена или таймаут во время выкладки; compose-файл неудачной попытки |
| `state/update.lock` | оба скрипта | Замок: одна выкладка за раз (ждёт до 600 с, иначе код 75) |
| `backups/` | `backup`, `update.sh` | Ежедневные дампы и `*-predeploy-*.dump` перед каждой сменой версии (если работает `db`) |

`state/`, `incoming/`, `backups/` — права `700` (их ставит `runner-deploy.sh`): в `state/` логи сбоев, в `backups/` — данные
пользователей. Каталоги с другим владельцем, которому нельзя сменить права, — код 1, ничего не меняется.

## Коды выхода

`runner-deploy.sh` и `update.sh` используют одни коды; задача `deploy` падает при любом коде ≠ 0.

| Код | Что значит | Что делать |
|---|---|---|
| 0 | Выкладка выполнена или эта версия уже стоит (та же ссылка и тот же ID образа, `compose.yaml` не менялся, `/health/ready` отвечает) | — |
| 1 | Сбой; прежняя версия возвращена. При первой выкладке или если та же версия стояла, но не была готова, откатывать некуда (отката нет). Также: не прочитан `main`, не выполнен `docker compose ps`, не скачан образ, не сделан бэкап, не выставлены права каталогов — тогда ничего не менялось | `state/last-failure.log`, `state/last-run.log` |
| 2 | Сбой, и откат не удался | Вручную: раздел «Откат», «Код 2» |
| 64 | Неверный вход: тег не `sha-<7 строчных hex>`, коммит не последний в `main`, плохой `DEPLOY_DIR` (не абсолютный, не существует, внутри папки runner или её предок — например `/`), нет `.env`. Ничего не менялось | Причина — в логе и Summary |
| 75 | Замок не взят за 600 с — идёт другое обновление. Ничего не менялось | Дождаться и перезапустить последний прогон |

## Защита runner в публичном репозитории

Репозиторий публичный: любой может открыть PR из форка. Self-hosted runner выполняет код на сервере, у его пользователя
есть доступ к docker (почти root) и к `.env`, поэтому код чужой ветки на runner попасть не должен.

> **Ограничение — для PR из форков проверки ниже не защищают.** На событие `pull_request` GitHub берёт workflow
> **из самого PR**: автор форка может в своём `ci.yml` убрать `if`, удалить запуск `check-workflows.py`, добавить задачу
> на метку `epic-free-games-bot` без `environment` — и она выполнится на сервере. Окружение `production` тоже не мешает:
> его ограничение действует только на задачи, которые на него ссылаются. Проверки в CI ловят **наши** ошибки в `main`
> (случайно добавленный триггер или задачу без `if`), но не злонамеренный PR.
>
> **Единственный барьер — ручное одобрение запуска** (настройка 1 ниже): workflow PR из форка не стартует, пока
> владелец не нажмёт *Approve and run*. Перед одобрением **обязательно** читать diff в `.github/**` и `deploy/**`;
> PR, которые трогают эти пути, не одобрять без полного ревью (а лучше — не одобрять вовсе и переносить изменения
> своим коммитом). Право записи в репозиторий никому не выдавать: ветки участников с правом записи запускают
> workflow без одобрения.

**Проверяет CI** (задача `lint`, `deploy/check-workflows.py`; не пройдёт — `publish` и `deploy` не запустятся) — защита
от собственных ошибок в `main`:
- нет триггеров `pull_request_target` и `workflow_run` (они запускают workflow с правами основного репозитория);
- у любой задачи, которая может попасть на self-hosted runner (метка `self-hosted`, любая метка не машины GitHub,
  группа runner), есть `if` с `github.event_name == 'push'` **и** `github.ref == 'refs/heads/main'` (без `||` и `!`);
- `runs-on` не выражение и не `matrix`; задачи не вызывают reusable workflow (`uses:`) — их нельзя проверить статически.

**Делает владелец в настройках GitHub** (один раз; CI их не видит):
1. Settings → Actions → General → *Approval for running fork pull request workflows from contributors*:
   **Require approval for all external contributors**. Это главный барьер (см. «Ограничение» выше).
2. Там же, *Workflow permissions*: **Read repository contents and packages permissions**; флажок
   *Allow GitHub Actions to create and approve pull requests* — снят. (`publish` сам запрашивает `packages: write`.)
3. Settings → Environments → **New environment `production`** → *Deployment branches and tags*:
   **Selected branches and tags** → правило `main`. Сюда же можно положить переменную `DEPLOY_DIR`, если каталог не по умолчанию.
4. Settings → Rules → Rulesets → **New branch ruleset** для `main` (*Include default branch*), включить **Restrict deletions**
   и **Block force pushes**. Иначе подменённая история `main` попала бы на сервер.
5. Секреты в задачу `deploy` не добавлять: ей они не нужны (репозиторий и образ публичные), `GITHUB_TOKEN` — только `contents: read`,
   `persist-credentials: false`.

Лог Actions тоже публичный: скрипты выкладки пишут в него только свои строки (без `set -x`); вывод docker — в
`state/last-run.log`, логи `app` — в `state/last-failure.log`, от бэкапа — только путь файла; `.env` не выводится,
`compose config` без `--quiet` не вызывается.

## Сервер: пользователь, runner, каталог

Предполагается Linux (например, Ubuntu Server) с Docker Engine и плагином compose; на сервере уже работает ScreenshotCatalog
со своим runner.

1. **Пакеты:** Docker Engine (docs.docker.com, `docker compose version`), `git`, `curl`, `flock` (util-linux) — в Ubuntu обычно есть.
2. **Отдельный пользователь `gh-runner-epic` без sudo** — только для этого репозитория. Пользователя runner
   ScreenshotCatalog не переиспользовать: один uid — это доступ к `.env` и бэкапам друг друга (`chmod 600`/`700` от своего
   же пользователя не защищают), и задача одного репозитория могла бы прочитать секреты другого.
   ```
   sudo adduser --disabled-password --gecos "" gh-runner-epic
   sudo usermod -aG docker gh-runner-epic
   ```
   > **Внимание:** группа `docker` — это почти root (можно смонтировать любой каталог хоста в контейнер), поэтому
   > отдельный пользователь защищает от случайностей, но не от злонамеренного кода на runner. На runner должен попадать
   > только код из `main` — см. «Защита».
3. **Отдельный runner и служба на этот репозиторий** (runner ScreenshotCatalog не переиспользовать — он зарегистрирован на другой репозиторий):
   GitHub → Settings → Actions → Runners → **New self-hosted runner** (Linux, x64) — там команды скачивания и одноразовый токен.
   Ставить в папку пользователя, например `/home/gh-runner-epic/actions-runner`, от имени `gh-runner-epic`:
   ```
   ./config.sh --url https://github.com/romasakh27/EpicFreeGamesBot --token <токен со страницы> \
     --name <имя-сервера>-epic --labels epic-free-games-bot --work _work --unattended
   sudo ./svc.sh install gh-runner-epic && sudo ./svc.sh start
   ```
   Метка **`epic-free-games-bot`** обязательна — по ней задача `deploy` находит runner. Токен регистрации одноразовый, его нигде не сохранять.
4. **Каталог выкладки** — не внутри папки runner и не её предок, например не `/` или `/home` (иначе `64`):
   ```
   sudo mkdir -p /opt/epic-free-games-bot
   sudo chown gh-runner-epic:gh-runner-epic /opt/epic-free-games-bot && sudo chmod 750 /opt/epic-free-games-bot
   ```
   Другой путь — переменная `DEPLOY_DIR` (Settings → Secrets and variables → Actions → Variables или в окружении `production`);
   путь абсолютный.
5. **`.env`** (владелец `gh-runner-epic`, права 600): содержимое `deploy/.env.example`, значения — из `.env` домашнего ПК
   (лучше уже **перевыпущенные**, см. `sensitive-files.md`). `APP_IMAGE` оставить `ghcr.io/romasakh27/epic-free-games-bot:latest`:
   из него берётся только имя образа, тег задаёт выкладка.
   ```
   sudo -u gh-runner-epic install -m 600 /dev/null /opt/epic-free-games-bot/.env
   sudo -u gh-runner-epic nano /opt/epic-free-games-bot/.env
   ```

## Соседство с ScreenshotCatalog

- **Память:** у нас четыре контейнера (`app` на .NET, PostgreSQL, `backup`, `ngrok`). Перед первой выкладкой и через сутки после —
  `free -h` и `docker stats --no-stream`; если памяти мало — сначала смотреть на `app` и `db`.
- **Порты:** наш стек публикует только `127.0.0.1:8080` (`app`, по нему `update.sh` проверяет `/health/ready`) и
  `127.0.0.1:4040` (инспектор ngrok). ScreenshotCatalog публикует свой сервер на `${TAILSCALE_IP}:${SERVER_PORT:-8080}` —
  это другой адрес, конфликта нет, пока никто не занял именно `127.0.0.1:8080` или `0.0.0.0:8080`. Проверка перед первой
  выкладкой: `ss -ltnp | grep -E ':(8080|4040)\b'`. Если занято — менять левый порт в `deploy/compose.yaml` и
  `READY_URL` по умолчанию в `deploy/update.sh` (коммитом в `main`).
- **Имя проекта compose:** `name: epic-free-games-bot` в `compose.yaml` — контейнеры `epic-free-games-bot-*`, тома
  `epic-free-games-bot_*`; у ScreenshotCatalog — `screenshot-catalog`. `docker compose` запускать только из своего каталога;
  `down -v` удаляет базу.
- **Образы:** `update.sh` удаляет только образы `ghcr.io/romasakh27/epic-free-games-bot:*` (остаются 5 новейших, текущий и прежний).
  Глобальный `docker image prune` / `system prune` наш скрипт не делает; чужие образы, контейнеры и тома не трогает.
- **Runner:** у каждого репозитория своя служба runner, своя метка и свой пользователь (`gh-runner-epic` — только наш);
  выкладки двух проектов друг друга не ждут.

## Первая выкладка

1. Настройки GitHub — раздел «Защита» (пункты 1–4).
2. Сервер — раздел «Сервер» (пользователь, runner в статусе *Idle* на странице Runners, каталог, `.env`).
3. **Остановить бота и туннель на домашнем ПК** — иначе Telegram ответит 409 (один long polling на токен),
   а ngrok не отдаст домен второму агенту: `podman compose --profile tunnel down` (на домашнем ПК, в корне репозитория).
4. **Перенести данные** (по желанию; иначе база пустая и снова понадобится `/claim`) — до первой выкладки:
   ```
   # домашний ПК: свежий дамп
   podman compose exec -T db pg_dump --format=custom -U <POSTGRES_USER> <POSTGRES_DB> > home.dump
   # сервер, от gh-runner-epic, в каталоге выкладки: compose.yaml — копия deploy/compose.yaml из main
   docker compose up -d db
   docker compose exec -T db pg_restore --clean --if-exists --no-owner -U <POSTGRES_USER> -d <POSTGRES_DB> < home.dump
   ```
5. **Запуск:** push в `main` или *Re-run jobs* у **последнего** прогона CI в `main`. Задача `deploy` при первой выкладке
   поднимает весь стек (`db`, `backup`, `ngrok`, `app`). Если `db` уже запущена (например, после переноса данных в п. 4),
   перед запуском `app` делается бэкап `*-predeploy-*.dump`; если `db` не запущена — бэкапа нет. При сбое — код 1 без отката
   (прежнего `app` нет).

**Ручной чек-лист** (то, что CI проверить не может):
- [ ] Задача «Выкладка на сервер» зелёная, выполнялась на нашем runner (в логе — имя runner), в Summary — «код 0».
- [ ] В логе задачи нет вывода docker, содержимого `.env` и логов `app` — только строки `[время] …`.
- [ ] На сервере в каталоге выкладки: `docker compose ps` — все `running`, `db` — `healthy`; `cat state/current-image` —
      `ghcr.io/romasakh27/epic-free-games-bot:sha-<7> sha256:…`; `curl -fsS http://127.0.0.1:8080/health/ready` → `Healthy`.
- [ ] `.env` не изменился (`ls -l .env` — `-rw-------`, владелец `gh-runner-epic`).
- [ ] Mini App открывается из Telegram, «Админка → Статус» показывает версию `1.0.0+<коммит>`; бот отвечает.
- [ ] `flock --version` работает от `gh-runner-epic` (без него выкладка завершится кодом 1, ничего не меняя).
- [ ] Re-run **старого** прогона `main` → код 64 «is not the latest commit of main», версия на сервере не изменилась.
- [ ] `ls -ld state backups incoming` — `drwx------`, владелец `gh-runner-epic`.
- [ ] PR из форка ждёт одобрения (*Approve and run*) и без него не запускается; PR из ветки не запускает задачу `deploy`
      (в прогоне её нет или она *skipped*). Одобрять PR из форка — только после чтения diff в `.github/**` и `deploy/**`.
- [ ] Ручной откат работает: `./update.sh sha-<предыдущий>` → 0, затем `./update.sh sha-<текущий>` → 0.
- [ ] Настройки GitHub: одобрение для всех внешних участников, Workflow permissions — read, `production` — только `main`,
      ruleset на `main` (Restrict deletions, Block force pushes).

## Как выкатывается новая версия

`git push` (или слияние ветки) в `main` → CI зелёный → образ `sha-<7>` в GHCR → задача `deploy` ставит его на сервер.
Версия на сервере — «Админка → Статус» и `state/current-image`.

- **Файлы `deploy/`** приходят из коммита сами: `update.sh` и `compose.yaml` (через `incoming/`; прежний — в `compose.yaml.prev`).
  `.env`, `state/`, `backups/` выкладка не перезаписывает. Новые переменные в `.env` добавлять вручную **до** push.
- **Миграции EF** применяются при старте приложения. Перед каждой сменой версии, если запущена `db` (даже без `app`),
  `update.sh` делает дамп `backups/*-predeploy-*.dump` разовым контейнером сервиса `backup`
  (`docker compose run --rm --no-deps backup …`); не получилось — выкладка останавливается (код 1), ничего не меняется.
- **Пересоздаётся только `app`:** `update.sh` дожидается здоровой `db` (без пересоздания), пересоздаёт `app` с `--no-deps`,
  затем поднимает остальные сервисы, если они остановлены. `db` при смене версии не перезапускается.
- **«Уже стоит»** (код 0 без пересоздания) — только если у контейнера `app` та же ссылка (`Config.Image`) и тот же ID образа,
  `compose.yaml` не менялся и `/health/ready` отвечает. Не отвечает — обычная выкладка с бэкапом и пересозданием.
  Если и после пересоздания `app` не готов — код 1 без отката («is still not ready; no previous version to roll back to»):
  прежняя версия та же самая, откатывать некуда; логи — `state/last-failure.log`.
  Тот же образ под другой ссылкой (например, `:latest`) пересоздаётся.
- **Ручной `docker compose up -d`** в каталоге выкладки возьмёт тег из `.env` (`latest`) и пересоздаст `app` с ним.
  Если нужно — передавайте установленную ссылку: `APP_IMAGE="$(cut -d' ' -f1 state/current-image)" docker compose up -d`.
  `ps`, `logs`, `exec` можно без этого.

## Откат

- **Автоматически:** если новый `app` не ответил `Healthy` за 120 с (или запущен не с той ссылкой), `update.sh` сохраняет логи
  в `state/last-failure.log` и возвращает прежнюю ссылку образа (`Config.Image` прежнего контейнера, иначе — из
  `state/current-image`) и прежний `compose.yaml` — без `docker tag`. Код 1. Прежняя версия работает на той же базе: если
  неудачная успела применить миграцию, возможно понадобится восстановить `*-predeploy-*.dump`
  (команда — `architecture.md`, «Бэкап и восстановление»).
- **Отмена задачи или таймаут (25 мин):** `update.sh` ловит TERM/INT: во время переключения откатывает, в любом случае пишет
  `state/interrupted`. Runner после сигнала ждёт недолго, поэтому после отмены проверить `docker compose ps` и `state/`.
- **Вручную, на конкретную версию** (от `gh-runner-epic`, в каталоге выкладки):
  ```
  sudo -u gh-runner-epic bash -c 'cd /opt/epic-free-games-bot && ./update.sh sha-<7 символов коммита>'
  ```
  Это та же установка с бэкапом и проверкой здоровья. Следующий push в `main` снова поставит последний коммит —
  чтобы удержать старую версию, сделайте `git revert` в `main` (тогда выкладка поставит исправленный коммит)
  или остановите runner (`sudo ./svc.sh stop` в папке runner).
- **Код 2 (откат не удался):** в каталоге выкладки — `state/last-failure.log`, `state/last-run.log`, `docker compose ps`;
  поставить заведомо рабочую версию вручную `./update.sh sha-<рабочий>`; при поломке базы — восстановить `*-predeploy-*.dump`.

## Частые проблемы

| Симптом | Что делать |
|---|---|
| Задача `deploy` висит в *Queued* | Runner не в сети или без метки `epic-free-games-bot`: Settings → Actions → Runners; `sudo ./svc.sh status` в папке runner |
| Задача ждёт одобрения / «branch is not allowed to deploy» | Окружение `production` разрешено только для `main` — так и задумано |
| Код 64 «is not the latest commit of main» | Перезапущен старый прогон — перезапустите последний; откат — вручную `update.sh` |
| Код 64 про `DEPLOY_DIR` или `.env` | Каталог не существует, путь не абсолютный, внутри папки runner или её предок (например `/`), или нет `.env` |
| Код 75 | Идёт другое обновление (или завис ручной `update.sh`): `pgrep -af update.sh` |
| `state/last-run.log`: `denied` / `unauthorized` при pull | Пакет GHCR приватный — сделать публичным или `docker login ghcr.io` от `gh-runner-epic` |
| В логе app `409 Conflict` от Telegram | Бот запущен ещё где-то (домашний ПК) — остановить там |
| ngrok: домен уже занят | Агент ngrok работает на другой машине — остановить там |
| Mini App «Сервер недоступен» | `docker compose logs ngrok`; домен в `.env` совпадает с `API_BASE_URL` репозитория |
| Порт 8080 или 4040 занят | Раздел «Соседство с ScreenshotCatalog» |

Таймер systemd из прежней схемы (`epic-bot-update.timer`, `install-systemd.sh`) удалён. Сервер тогда ещё не настраивали,
снимать нечего; если всё же ставили — `sudo systemctl disable --now epic-bot-update.timer` и удалить юниты из `/etc/systemd/system`.
