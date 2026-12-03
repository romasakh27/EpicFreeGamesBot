import type { ReactNode } from 'react'
import type { ErrorText } from './errors'
import { openExternal } from './telegram'

export function Notice({ title, text, emoji = 'ℹ️' }: { title: string; text?: string; emoji?: string }) {
  return (
    <div className="notice">
      <div className="notice-emoji">{emoji}</div>
      <div className="notice-title">{title}</div>
      {text && <div className="notice-text">{text}</div>}
    </div>
  )
}

export function ErrorNotice({ error }: { error: ErrorText }) {
  return <Notice emoji="⚠️" title={error.title} text={error.text} />
}

export function Loading() {
  return <div className="loading">Загрузка…</div>
}

export function SearchBar({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  return (
    <input
      className="search"
      type="search"
      placeholder="Поиск по названию"
      value={value}
      onChange={(event) => onChange(event.target.value)}
    />
  )
}

export interface SegmentOption<T extends string> {
  value: T
  label: string
}

export function Segmented<T extends string>({
  options,
  value,
  onChange,
}: {
  options: SegmentOption<T>[]
  value: T
  onChange: (value: T) => void
}) {
  return (
    <div className="segmented" role="radiogroup">
      {options.map((option) => (
        <button
          key={option.value}
          type="button"
          role="radio"
          aria-checked={option.value === value}
          className={option.value === value ? 'active' : undefined}
          onClick={() => onChange(option.value)}
        >
          {option.label}
        </button>
      ))}
    </div>
  )
}

export interface CardAction {
  label: string
  onClick: () => void
  kind?: 'primary' | 'secondary' | 'danger'
}

/** Карточка игры: постер, название (ссылка в магазин), подписи и кнопки действий. */
export function GameCard({
  title,
  imageUrl,
  storeUrl,
  children,
  actions,
  busy,
}: {
  title: string
  imageUrl: string | null
  storeUrl: string | null
  children?: ReactNode
  actions: CardAction[]
  busy?: boolean
}) {
  return (
    <article className="card">
      {imageUrl ? (
        <img className="poster" src={imageUrl} alt="" loading="lazy" />
      ) : (
        <div className="poster poster-empty">🎮</div>
      )}
      <div className="card-body">
        {storeUrl ? (
          <button type="button" className="card-title link" onClick={() => openExternal(storeUrl)}>
            {title}
          </button>
        ) : (
          <div className="card-title">{title}</div>
        )}
        <div className="card-meta">{children}</div>
        <div className="card-actions">
          {actions.map((action) => (
            <button
              key={action.label}
              type="button"
              className={`btn btn-${action.kind ?? 'secondary'}`}
              disabled={busy}
              onClick={action.onClick}
            >
              {action.label}
            </button>
          ))}
        </div>
      </div>
    </article>
  )
}

export function Badge({ children, tone = 'neutral' }: { children: ReactNode; tone?: 'neutral' | 'accent' | 'success' }) {
  return <span className={`badge badge-${tone}`}>{children}</span>
}

export interface Tab<T extends string> {
  value: T
  label: string
  icon: string
}

export function TabBar<T extends string>({ tabs, value, onChange }: { tabs: Tab<T>[]; value: T; onChange: (value: T) => void }) {
  return (
    <nav className="tabbar">
      {tabs.map((tab) => (
        <button
          key={tab.value}
          type="button"
          className={tab.value === value ? 'active' : undefined}
          onClick={() => onChange(tab.value)}
        >
          <span className="tab-icon">{tab.icon}</span>
          <span className="tab-label">{tab.label}</span>
        </button>
      ))}
    </nav>
  )
}
