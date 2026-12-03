import type { GameSource, GiveawayPeriod } from './api'

// Даты показываем в часовом поясе бота (настройка на сервере, по умолчанию Asia/Tashkent).

export function formatDate(iso: string, timeZone: string) {
  return new Intl.DateTimeFormat('ru-RU', { timeZone, day: '2-digit', month: '2-digit', year: 'numeric' }).format(
    new Date(iso),
  )
}

export function formatPeriod(period: GiveawayPeriod, timeZone: string) {
  return `${formatDate(period.startsAt, timeZone)} — ${formatDate(period.endsAt, timeZone)}`
}

export const sourceLabels: Record<GameSource, string> = {
  giveaway: 'из раздачи',
  import: 'импорт',
  catalog: 'из каталога',
}
