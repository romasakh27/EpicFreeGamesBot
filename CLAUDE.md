# EpicFreeGamesBot — точка входа для Claude

Закрытый Telegram-бот на .NET 10 о бесплатных раздачах Epic Games Store, с коллекциями пользователей и Mini App.
Сейчас готов **этап 0 (каркас)**: структура решения, SeedWork, PostgreSQL, Serilog, Docker, CI. Логики бота ещё нет.
**Целевой замысел — [`docs/DESIGN.md`](docs/DESIGN.md) (v2, гриллинг 2026-12-01, одобрен 2026-12-02).** Он важнее старого кода;
старый дизайн лежит в `docs/archive/DESIGN-v1.md` только для справки.

**Перед работой прочитай базу знаний: [`docs/kb/README.md`](docs/kb/README.md).**
Начни с `overview.md` → `issues.md` → `open-questions.md`.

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
- Локальный запуск: профиль `http` → `http://localhost:5010`, нужна `ConnectionStrings:Postgres` (user-secrets).
- Прод: `docker compose up -d --build` (app + PostgreSQL 18), переменные — по `.env.example`.
- Эндпоинты: `/health/live`, `/health/ready`.
- **На машине владельца нет Docker**, и блокируются пакеты `xunit.analyzers` — см. `docs/kb/issues.md`.
- Работа по этапам DESIGN §12. Каждый этап ведётся в отдельной ветке.

## Поддержка базы знаний

После каждой сессии, где что-то выяснилось или изменилось, обнови соответствующий файл в `docs/kb/`
и добавь строку в `docs/kb/sessions-log.md`.
