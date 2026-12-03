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

export function formatDateTime(iso: string, timeZone: string) {
  return new Intl.DateTimeFormat('ru-RU', {
    timeZone,
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  }).format(new Date(iso))
}

/** 90 → «1 ч 30 мин», 180 → «3 ч», 15 → «15 мин». */
export function formatInterval(minutes: number) {
  const hours = Math.floor(minutes / 60)
  const rest = minutes % 60
  return [hours > 0 ? `${hours} ч` : '', rest > 0 ? `${rest} мин` : ''].filter(Boolean).join(' ') || '0 мин'
}
