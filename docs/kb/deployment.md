# Развёртывание на сервере (CI/CD)

Подготовлено 2026-12-03. **Сервер ещё не настроен** — ниже всё, что нужно для первой установки.
Схема проверена по частям (сборка образа с версией, `compose config`, shellcheck); целиком на сервере **[не проверено]**.

## Схема

```
git push в main
  └─ GitHub Actions: CI (тесты, сборка фронта, smoke-тест compose)
       └─ job publish: образ → ghcr.io/romasakh27/epic-free-games-bot:{latest, sha-<коммит>}
                                              ▲
сервер (без белого IP)                        │ раз в 5 минут: docker compose pull
  systemd-таймер → deploy/update.sh ──────────┘
     новый образ? → бэкап базы → пересоздать app → ждать /health/ready → не поднялось — откат
  docker compose (deploy/compose.yaml): app, db, backup, ngrok
```

- **CI** — `.github/workflows/ci.yml`. Job `publish` выполняется только на push в `main` и только если прошли `dotnet`, `web` и `compose`.
- **CD — pull-модель:** сервер сам проверяет реестр. С GitHub на сервер ничего не приходит, входящие порты не нужны.
- **Почему не self-hosted runner:** репозиторий публичный, а GitHub не рекомендует self-hosted runner для публичных репозиториев:
  workflow из чужого pull request может выполнить код на сервере. Pull-модель этого риска не несёт.
- **Фронт** по-прежнему публикуется на GitHub Pages (`pages.yml`), сервер его не касается. Адрес API в Pages
  (`API_BASE_URL`) — домен ngrok; домен тот же, просто агент ngrok переезжает на сервер.

## Файлы

| Путь | Что это |
|---|---|
| `deploy/compose.yaml` | Стек сервера: `app` из GHCR (без сборки), `db` (порт наружу не публикуется), `backup`, `ngrok` (включён всегда) |
| `deploy/.env.example` | Переменные сервера: `APP_IMAGE` + те же, что дома. Копия — `deploy/.env` (в git не попадает, `chmod 600`) |
| `deploy/update.sh` | Обновление: pull → бэкап `*-predeploy-*.dump` → `up -d app` → `/health/ready` (120 с) → откат при неудаче |
| `deploy/install-systemd.sh` | Ставит юниты из `deploy/systemd/` с путём к репозиторию и включает таймер |
| `deploy/systemd/epic-bot-update.{service,timer}` | Запуск `update.sh` через 2 мин после загрузки и затем каждые 5 мин |
| `deploy/backups/`, `deploy/state/` | Дампы и состояние обновлений (`current-image`, `failed-image`, lock) — только на сервере |

## Однократная подготовка GitHub

1. **Сделано 2026-12-03:** CI/CD влит в `main`, job `publish` создал пакет `epic-free-games-bot` в GHCR (теги `latest`, `sha-1d41caa`).
2. **Пакет публичный** — проверено 2026-12-03: манифест `latest` отдаётся анонимно (видимость, судя по всему, унаследована от
   публичного репозитория). Сервер скачивает образ без логина. Секретов в образе нет: они передаются только через `deploy/.env`.
   Если пакет когда-нибудь станет приватным: GitHub → профиль → Packages → `epic-free-games-bot` → Package settings →
   Change visibility → Public, либо на сервере `docker login ghcr.io` с личным токеном (права `read:packages`).

## Первая установка на сервере

Предполагается Linux (например, Ubuntu Server) с Docker Engine и плагином compose. Podman тоже подойдёт
(`DOCKER=podman` для `update.sh`), но скрипт написан и проверен в расчёте на Docker.

1. **Docker:** установить Docker Engine по инструкции docs.docker.com для своего дистрибутива; проверить `docker compose version`.
   Нужны также `git`, `curl` и `flock` (пакет util-linux; в Ubuntu всё это обычно уже есть).
2. **Репозиторий:**
   ```
   sudo git clone https://github.com/romasakh27/EpicFreeGamesBot.git /opt/epic-free-games-bot
   cd /opt/epic-free-games-bot/deploy
   ```
3. **Секреты:** `cp .env.example .env && chmod 600 .env`, заполнить — значения из `.env` домашнего ПК
   (лучше уже **перевыпущенные**, см. `sensitive-files.md`). `APP_IMAGE` оставить `...:latest`.
4. **Остановить бота и туннель на домашнем ПК** — иначе Telegram ответит 409 (один long polling на токен),
   а ngrok не отдаст домен второму агенту:
   ```
   podman compose --profile tunnel down        # на домашнем ПК, в корне репозитория
   ```
5. **Перенести данные** (иначе база пустая и снова понадобится `/claim`):
   ```
   # домашний ПК: свежий дамп
   podman compose exec -T db pg_dump --format=custom -U <POSTGRES_USER> <POSTGRES_DB> > home.dump
   # скопировать home.dump на сервер (scp, флешка), затем на сервере:
   docker compose up -d db
   docker compose exec -T db pg_restore --clean --if-exists --no-owner -U <POSTGRES_USER> -d <POSTGRES_DB> < home.dump
   ```
6. **Запуск всего стека:** `docker compose up -d` → `docker compose ps` (все `running`, `db` — `healthy`) →
   `curl -fsS http://127.0.0.1:8080/health/ready` → `Healthy`. В логах app: `Telegram bot ... started (long polling)`.
7. **Автообновление:** `sudo ./install-systemd.sh` → таймер в `systemctl list-timers`.
8. **Проверка:** Mini App открывается из Telegram, в «Админка → Статус» видна версия `1.0.0+<коммит>`.

## Как выкатывается новая версия

`git push` (или слияние ветки) в `main` → CI зелёный → образ `latest` в GHCR → в течение ~5 минут сервер его подхватит.
Версию на сервере видно в «Админка → Статус» и в `deploy/state/current-image`.

- **Журнал обновлений:** `journalctl -u epic-bot-update.service` (пустые запуски ничего не пишут).
- **Обновить сейчас:** `sudo systemctl start epic-bot-update.service` или `./update.sh`.
- **Миграции EF** применяются при старте приложения. Перед каждым обновлением `update.sh` делает дамп `backups/*-predeploy-*.dump`.
- **Изменения самих файлов `deploy/`** (compose, скрипт) таймер не подтягивает — это осознанно: на сервер автоматически
  приходит только проверенный образ. После таких изменений: `git pull && docker compose up -d` (и `sudo ./install-systemd.sh`, если менялись юниты).

## Откат и закрепление версии

- **Автоматически:** если новый `app` не ответил `Healthy` за 120 с, `update.sh` возвращает прежний образ и записывает
  неудачный в `state/failed-image` — он больше не ставится; следующий новый образ из `main` поставится как обычно.
  Прежний образ запускается на той же базе: если неудачная версия успела применить миграцию, возможно понадобится
  восстановить `*-predeploy-*.dump` (команда — `architecture.md`, «Бэкап и восстановление»).
- **Вручную, на конкретную версию:** в `deploy/.env` указать `APP_IMAGE=ghcr.io/romasakh27/epic-free-games-bot:sha-<7 символов коммита>`
  и `docker compose up -d app`. Таймер будет держать эту версию, пока в `.env` не вернётся `latest`.
- **Остановить автообновление:** `sudo systemctl disable --now epic-bot-update.timer`.

## Частые проблемы

| Симптом | Что делать |
|---|---|
| `update.sh`: `denied` / `unauthorized` при pull | Пакет GHCR приватный — сделать публичным или `docker login ghcr.io` |
| В логе app `409 Conflict` от Telegram | Бот запущен ещё где-то (домашний ПК) — остановить там |
| ngrok: домен уже занят | Агент ngrok работает на другой машине — остановить там |
| Mini App «Сервер недоступен» | `docker compose logs ngrok`; домен в `.env` совпадает с `API_BASE_URL` репозитория |
| Таймер молчит | `systemctl status epic-bot-update.timer`, `journalctl -u epic-bot-update.service` |
