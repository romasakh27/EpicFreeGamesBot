# Mini App (фронт)

Telegram Mini App бота: вкладки «Коллекция», «Игнор», «Раздачи» (каталог всех раздач), «Профиль» (переключатель уведомлений и Excel: шаблон, импорт, экспорт)
и для Admin/Owner — «Админка» (заявки, пользователи и роли, статус бота, настройки — только Owner).
Замысел — `docs/DESIGN.md` §4.3–4.4, API — `docs/kb/architecture.md` («API Mini App», «API админ-панели»).

Стек: React 19, TypeScript, Vite, `@telegram-apps/sdk-react` v3. UI — свои компоненты на CSS-переменных темы Telegram
(`--tg-theme-*`): `@telegram-apps/telegram-ui` поддерживает только React 18.

## Команды

```
npm ci          # зависимости по package-lock.json
npm run dev     # http://localhost:5173/EpicFreeGamesBot/, /api проксируется на http://localhost:5010 (dotnet run)
npm run lint    # oxlint
npm run build   # проверка типов и сборка в dist/
```

## Как устроено

| Файл | Что делает |
|---|---|
| `src/main.tsx` | Запуск SDK (`initTelegram`) до первого рендера |
| `src/telegram.ts` | SDK: тема в CSS-переменные, `ready`, развернуть, `initData`, ссылки, вибро-отклик, окно подтверждения (`confirmAction`) |
| `src/api.ts` | Клиент API: `Authorization: tma <initData>`, `ngrok-skip-browser-warning: 1`, адрес из `VITE_API_BASE_URL` |
| `src/errors.ts` | Тексты ошибок: 401 — открыть заново, 403 — «Нет доступа, напишите боту /start», 503 — обслуживание; в админке — текст сервера (`describeActionError`) |
| `src/App.tsx` | Загрузка профиля, вкладки. Экран монтируется заново при смене вкладки — данные всегда свежие |
| `src/screens/*` | Экраны вкладок |
| `src/screens/ExcelSection.tsx` | Excel в профиле: шаблон и экспорт в чат, загрузка .xlsx и отчёт импорта |
| `src/screens/AdminScreen.tsx`, `src/screens/admin/*` | Админка: заявки и пользователи (`UsersSection`), статус бота и «Проверить Epic сейчас» (`BotStatusSection`), настройки (`SettingsSection`) |
| `src/components.tsx` | Карточка игры, поиск, переключатели, нижняя панель |

## Сборка для GitHub Pages

- `base: '/EpicFreeGamesBot/'` в `vite.config.ts` — сайт проекта: `https://<логин>.github.io/EpicFreeGamesBot/`.
- `VITE_API_BASE_URL` — публичный адрес API (домен ngrok, `https://…`). В CI берётся из переменной репозитория `API_BASE_URL`
  (`.github/workflows/pages.yml`). Пусто — запросы идут на тот же origin (только для локальной разработки).

## Ограничения

- Вне Telegram приложение не работает: API требует подписанный `initData`. Проверять — в самом Telegram.
- `npm audit` сообщает об уязвимостях `valibot` внутри SDK Telegram (версии закреплены SDK). Риск принят — см. `docs/kb/issues.md`.
