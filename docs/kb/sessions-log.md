# Журнал сессий

Новые записи — сверху. Кратко: дата, что сделано, что выяснилось, что изменено в репозитории.

## 2026-12-02 — этап 0: каркас

- Ветка `stage-0-skeleton`. Удалены прототип (`EpicFreeGamesBot.API`, старый `Domain`, `.sln`), создана структура `src/` и `tests/` на .NET 10 (`.slnx`, `global.json`, `Directory.*.props`).
- SeedWork перенесён с исправлениями. Добавлены пустой `AppDbContext` + Npgsql, Serilog, `/health/live` и `/health/ready`, Dockerfile, compose (app + PostgreSQL 18), `.env.example`, CI.
- Тесты: 16 юнит + 2 интеграционных. Локально 17 проходят, 1 пропущен (нет Docker); при `CI=true` без Docker тест падает (проверено).
- Выяснилось: в сети владельца блокируется скачивание `xunit.analyzers`; `curl` из Git Bash не работает с TLS; Docker не установлен. Подробности — issues.md.
- Не проверено локально (проверит CI): сборка образа, запуск compose, интеграционный тест с БД, синтаксис YAML.
- Решения владельца: этапы вливаются через PR; пока всё запускается локально, на сервер не выкладываем. В `.env` добавлены `POSTGRES_*`.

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
