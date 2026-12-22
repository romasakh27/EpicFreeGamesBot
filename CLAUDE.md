# EpicFreeGamesBot — точка входа для Claude

Закрытый Telegram-бот на .NET 10 о бесплатных раздачах Epic Games Store, с коллекциями пользователей и Mini App.
Готовы **этап 0 (каркас)** и **этап 1 (ядро бота)**: заявки и одобрение, `/claim`, проверка Epic и рассылка с кнопками, `/free`.
Готов и **этап 2 (Mini App: база)** — проверен владельцем 2026-12-03.
Готов и **этап 3 (админ-панель)** — проверен владельцем 2026-12-03.
Готов и **этап 4 (Excel)** — проверен владельцем 2026-12-03. Все этапы DESIGN §12 выполнены; новые задачи — только по заданию владельца.
Состояние этапов — `docs/kb/overview.md`.
**Целевой замысел — [`docs/DESIGN.md`](docs/DESIGN.md) (v2, гриллинг 2026-12-01, одобрен 2026-12-02).** Он важнее старого кода;
старый дизайн лежит в `docs/archive/DESIGN-v1.md` только для справки.

**Новая машина или первая сессия? Начни с [`docs/kb/handoff.md`](docs/kb/handoff.md)**: там развёртывание,
текущее состояние и техническое задание следующего этапа. Память Claude между машинами не переносится — всё нужное лежит в репозитории.

Затем база знаний: [`docs/kb/README.md`](docs/kb/README.md) → `overview.md` → `issues.md` → `open-questions.md`.

## Жёсткие правила

- **Не открывать файлы с секретами.** Список путей — `docs/kb/sensitive-files.md`.
  В том числе `.env`, `ngrok.yml` и старые `EpicFreeGamesBot.API/appsettings*.json` в истории git — владелец просил не читать даже их структуру.
  Новые `src/EpicFreeGamesBot.Host/appsettings*.json` секретов не содержат по правилу проекта (секреты — только в `.env` и user-secrets).
- В базу знаний и коммиты — никаких токенов, ключей, строк подключения, email-адресов.
- Код и конфиги меняем только по явному заданию владельца.
- Общение и документация — на русском.

## Быстрые факты

- Решение `EpicFreeGamesBot.slnx`: `src/` — Domain ← Application ← Infrastructure ← Host; `tests/` — UnitTests, IntegrationTests.
- SDK закреплён в `global.json` (10.0.x). Версии пакетов — только в `Directory.Packages.props`. Предупреждения = ошибки.
- Сборка: `dotnet build EpicFreeGamesBot.slnx`. Тесты: `dotnet test --solution EpicFreeGamesBot.slnx` (Microsoft.Testing.Platform).
- Локальный запуск: база в Podman (`podman compose up -d db`, порт `127.0.0.1:5433`), приложение — `dotnet run` в Windows (`http://localhost:5010`), строка подключения и токен бота в user-secrets. Пошагово — `docs/kb/architecture.md`.
- Миграции EF: `dotnet tool restore`, затем `dotnet ef migrations add …` (команда целиком — в `architecture.md`).
- Тексты бота — только в `src/EpicFreeGamesBot.Application/Bot/BotTexts.cs`.
- Полный стек: `compose up -d --build` (app + PostgreSQL 18), переменные — по `.env.example`. На машине владельца не собирается (см. ниже), проверяется в CI.
- Эндпоинты: `/health/live`, `/health/ready`, API Mini App `/api/*` и админки `/api/admin/*` (аутентификация `Authorization: tma <initData>`, см. `architecture.md`).
- **Сервер (CI/CD):** CI публикует образ в GHCR после зелёных тестов на `main`; затем задача «Выкладка на сервер» на self-hosted runner сервера ставит образ `sha-<7>` (`deploy/runner-deploy.sh` → `deploy/update.sh`, бэкап, проверка здоровья, откат). Выкладывается только последний коммит `main`. Сервер пока не настроен — пошагово в `docs/kb/deployment.md`.
- Фронт Mini App — `web/` (React + TS + Vite): `npm ci`, `npm run lint`, `npm run build`; публикация на GitHub Pages — `.github/workflows/pages.yml`.
- **Домашний ПК владельца** (основной с 2026-12-02): Podman, TLS-расшифровки нет, Python и `gh` нет — см. `docs/kb/issues.md`, «Среда: домашний ПК».
- **Рабочий ПК владельца**: сеть расшифровывает TLS (Palo Alto), поэтому HTTPS из контейнеров, агент ngrok и пакеты `xunit.analyzers` там не работают — см. `docs/kb/issues.md`.
- Бот с одним токеном может работать только в одном месте (long polling): перед запуском убедись, что он не запущен на другой машине.
- Работа по этапам DESIGN §12: отдельная ветка на этап → тесты и ручная проверка владельцем → Claude вливает в `main` и делает push **без PR** (решение владельца). CI проверяет `main`.

## Поддержка базы знаний

После каждой сессии, где что-то выяснилось или изменилось, обнови соответствующий файл в `docs/kb/`
и добавь строку в `docs/kb/sessions-log.md`.
