# EpicFreeGamesBot — точка входа для Claude

Telegram-бот на .NET 9 (ASP.NET Core, webhook), который берёт бесплатные раздачи из Epic Games Store
и шлёт их пользователю. Сейчас в коде ранний прототип + заготовка DDD-домена.
**Целевой замысел — [`docs/DESIGN.md`](docs/DESIGN.md) (v2, гриллинг 2026-12-01, одобрен 2026-12-02).** Он важнее старого кода;
старый дизайн лежит в `docs/archive/DESIGN-v1.md` только для справки.

**Перед работой прочитай базу знаний: [`docs/kb/README.md`](docs/kb/README.md).**
Начни с `overview.md` → `issues.md` → `open-questions.md`.

## Жёсткие правила

- **Не открывать файлы с секретами.** Список путей — `docs/kb/sensitive-files.md`.
  В том числе `.env`, `EpicFreeGamesBot.API/appsettings*.json`, `ngrok.yml` — владелец просил не читать даже их структуру.
- В базу знаний и коммиты — никаких токенов, ключей, строк подключения, email-адресов.
- Код и конфиги меняем только по явному заданию владельца.
- Общение и документация — на русском.

## Быстрые факты

- Решение: `EpicFreeGamesBot.sln` → `EpicFreeGamesBot.API` (webhook) + `EpicFreeGamesBot.Domain` (не подключён к API).
- Сборка: `dotnet build EpicFreeGamesBot.sln` — проходит (0 ошибок, 12 nullable-предупреждений в Domain; проверено 2026-12-01).
- Запуск локально: профиль `http` → `http://localhost:5010`; в Docker — `compose.yaml` (api на 8080 + ngrok-туннель).
- Webhook-эндпоинт: `POST /api/webhook`.
- Тестов нет. README нет.

## Поддержка базы знаний

После каждой сессии, где что-то выяснилось или изменилось, обнови соответствующий файл в `docs/kb/`
и добавь строку в `docs/kb/sessions-log.md`.
