import { useEffect, useMemo, useState } from 'react'
import { createApi, type Api, type Me } from './api'
import { ErrorNotice, Loading, Notice, TabBar, type Tab } from './components'
import { describeError, type ErrorText } from './errors'
import { AdminScreen } from './screens/AdminScreen'
import { CatalogScreen } from './screens/CatalogScreen'
import { MyGamesScreen } from './screens/MyGamesScreen'
import { ProfileScreen } from './screens/ProfileScreen'

type TabValue = 'collection' | 'ignored' | 'catalog' | 'profile' | 'admin'

const tabs: Tab<TabValue>[] = [
  { value: 'collection', label: 'Коллекция', icon: '✅' },
  { value: 'ignored', label: 'Игнор', icon: '🚫' },
  { value: 'catalog', label: 'Раздачи', icon: '🎁' },
  { value: 'profile', label: 'Профиль', icon: '👤' },
]

/** Вкладка админ-панели — только Admin и Owner (DESIGN.md §4.4). */
const adminTab: Tab<TabValue> = { value: 'admin', label: 'Админка', icon: '🛡' }

export default function App({ initData }: { initData: string | undefined }) {
  const api = useMemo(() => (initData ? createApi(initData) : null), [initData])

  if (!api) {
    return (
      <Notice
        emoji="🤖"
        title="Откройте приложение из Telegram"
        text="Mini App работает только внутри бота: кнопка «Коллекция» в меню чата."
      />
    )
  }

  return <Main api={api} />
}

function Main({ api }: { api: Api }) {
  const [me, setMe] = useState<Me | null>(null)
  const [error, setError] = useState<ErrorText | null>(null)
  const [tab, setTab] = useState<TabValue>('collection')

  useEffect(() => {
    api.me().then(setMe, (reason: unknown) => setError(describeError(reason)))
  }, [api])

  if (error) {
    return <ErrorNotice error={error} />
  }

  if (!me) {
    return <Loading />
  }

  const isAdmin = me.role === 'admin' || me.role === 'owner'

  // Экран монтируется заново при смене вкладки — данные всегда свежие (статусы могли поменяться в чате).
  return (
    <div className="app">
      <main>
        {tab === 'collection' && <MyGamesScreen key="collection" api={api} status="collection" timeZone={me.timeZone} />}
        {tab === 'ignored' && <MyGamesScreen key="ignored" api={api} status="ignored" timeZone={me.timeZone} />}
        {tab === 'catalog' && <CatalogScreen api={api} timeZone={me.timeZone} />}
        {tab === 'profile' && <ProfileScreen api={api} me={me} onChange={setMe} />}
        {tab === 'admin' && isAdmin && <AdminScreen api={api} me={me} />}
      </main>
      <TabBar tabs={isAdmin ? [...tabs, adminTab] : tabs} value={tab} onChange={setTab} />
    </div>
  )
}
