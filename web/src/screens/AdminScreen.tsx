import { useState } from 'react'
import type { Api, Me } from '../api'
import { Segmented, type SegmentOption } from '../components'
import { BotStatusSection } from './admin/BotStatusSection'
import { SettingsSection } from './admin/SettingsSection'
import { UsersSection } from './admin/UsersSection'

type Section = 'requests' | 'users' | 'status' | 'settings'

/** Админ-панель (DESIGN.md §4.4): Admin и Owner; настройки — только Owner. */
export function AdminScreen({ api, me }: { api: Api; me: Me }) {
  const [section, setSection] = useState<Section>('requests')

  const sections: SegmentOption<Section>[] = [
    { value: 'requests', label: 'Заявки' },
    { value: 'users', label: 'Люди' },
    { value: 'status', label: 'Статус' },
    ...(me.role === 'owner' ? [{ value: 'settings' as const, label: 'Настройки' }] : []),
  ]

  return (
    <section className="screen">
      <Segmented options={sections} value={section} onChange={setSection} />
      {section === 'requests' && <UsersSection key="requests" api={api} me={me} onlyRequests />}
      {section === 'users' && <UsersSection key="users" api={api} me={me} />}
      {section === 'status' && <BotStatusSection api={api} timeZone={me.timeZone} />}
      {section === 'settings' && me.role === 'owner' && <SettingsSection api={api} />}
    </section>
  )
}
