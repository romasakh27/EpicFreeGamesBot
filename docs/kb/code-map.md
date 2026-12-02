# Карта кода

Состояние после **этапа 0** (2026-12-02, ветка `stage-0-skeleton`). Целевая картина — `docs/DESIGN.md`.
Код прототипа (webhook-бот, старый Domain) удалён из рабочего дерева. Он лежит в истории git: последний коммит с ним — `b6246b6`.

## Корень

| Путь | Что это |
|---|---|
| `EpicFreeGamesBot.slnx` | Решение (формат slnx): `src/`, `tests/`, Solution Items |
| `global.json` | SDK 10.0.x (`latestFeature`, без пререлизов, чтобы не подхватился установленный RC .NET 11) + `dotnet test` на Microsoft.Testing.Platform |
| `Directory.Build.props` | Общее для всех проектов: `net10.0`, nullable, implicit usings, **TreatWarningsAsErrors** |
| `Directory.Packages.props` | Центральное управление версиями NuGet (в csproj версий нет) |
| `compose.yaml` | Прод: `app` + `db` (PostgreSQL 18), тома `db_data` и `app_logs`, порт 8080 только на 127.0.0.1 |
| `.env.example` | Шаблон переменных (POSTGRES_*, TELEGRAM_BOT_TOKEN, NGROK_AUTHTOKEN, MINIAPP_URL) |
| `.env`, `ngrok.yml` | Локальные, в `.gitignore`, **не открывать** (sensitive-files.md) |
| `.dockerignore` | В контекст образа попадают только `global.json`, `Directory.*.props`, `src/` |
| `.github/workflows/ci.yml` | CI: сборка + тесты; сборка образа + compose + ожидание `/health/ready` |
| `docs/` | `DESIGN.md` (v2), `archive/DESIGN-v1.md`, `kb/` |
| `CLAUDE.md` | Точка входа для Claude |

## src/

| Проект | Зависит от | Содержимое сейчас |
|---|---|---|
| `EpicFreeGamesBot.Domain` | — | `SeedWork/`: `Entity` (UUID v7, равенство по типу+Id, доменные события), `ValueObject`, `Enumeration`, `IDomainEvent`, `DomainEventBase` (record) |
| `EpicFreeGamesBot.Application` | Domain | Пусто, наполнение на этапе 1 |
| `EpicFreeGamesBot.Infrastructure` | Application | `Persistence/AppDbContext` (без сущностей), `DependencyInjection.AddInfrastructure` (Npgsql + проверка БД), `HealthTags` |
| `EpicFreeGamesBot.Host` | Infrastructure | `Program.cs`: Serilog (консоль + файл `logs/app-.log`, 14 дней; в окружении Testing без файла), `/health/live`, `/health/ready`. `Dockerfile`. `UserSecretsId` для локальных секретов |

## tests/

| Проект | Что проверяет |
|---|---|
| `EpicFreeGamesBot.UnitTests` | SeedWork: равенство сущностей, объектов-значений и перечислений, доменные события (16 тестов) |
| `EpicFreeGamesBot.IntegrationTests` | Хост через `WebApplicationFactory`: `/health/*` с настоящим PostgreSQL (Testcontainers) и с недоступной БД. Без Docker тест с БД **пропускается локально и падает при `CI=true`** |

Тесты на xUnit v3 (`xunit.v3.core` + `xunit.v3.assert`, без анализаторов — см. issues.md) и Microsoft.Testing.Platform.
Запуск: `dotnet test --solution EpicFreeGamesBot.slnx`. В .NET 10 при MTP-режиме путь передаётся через `--solution`/`--project`.
