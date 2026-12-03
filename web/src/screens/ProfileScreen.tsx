import { useState } from 'react'
import type { Api, Me, Role } from '../api'
import { ErrorNotice } from '../components'
import { describeError, type ErrorText } from '../errors'
import { notifyError, notifySuccess } from '../telegram'
import { ExcelSection } from './ExcelSection'

const roleLabels: Record<Role, string> = {
  user: 'Пользователь',
  admin: 'Администратор',
  owner: 'Владелец',
}

/** Профиль и переключатель уведомлений (DESIGN.md §4.3, §4.6). */
export function ProfileScreen({ api, me, onChange }: { api: Api; me: Me; onChange: (me: Me) => void }) {
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<ErrorText | null>(null)

  async function toggleNotifications() {
    const enabled = !me.notificationsEnabled
    setBusy(true)
    try {
      await api.setNotifications(enabled)
      onChange({ ...me, notificationsEnabled: enabled })
      setError(null)
      notifySuccess()
    } catch (reason) {
      setError(describeError(reason))
      notifyError()
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="screen">
      <div className="section">
        <div className="profile-name">{me.name}</div>
        <div className="hint">
          {me.username ? `@${me.username} · ` : ''}
          {roleLabels[me.role]}
        </div>
      </div>

      <div className="section">
        <label className="switch-row">
          <span>
            <span className="switch-title">Уведомления о раздачах</span>
            <span className="hint">Бот присылает новые бесплатные игры, кроме тех, что в коллекции или игноре.</span>
          </span>
          <input
            type="checkbox"
            role="switch"
            className="switch"
            checked={me.notificationsEnabled}
            disabled={busy}
            onChange={toggleNotifications}
          />
        </label>
      </div>

      {error && <ErrorNotice error={error} />}

      <ExcelSection api={api} />
    </section>
  )
}
