import { useEffect, useState } from 'react'
import type { Api, GameStatus, MyGame, MyGamesSort } from '../api'
import { ErrorNotice, GameCard, Loading, Notice, SearchBar, Segmented } from '../components'
import { describeError, type ErrorText } from '../errors'
import { formatDate, sourceLabels } from '../format'
import { useDebounced } from '../hooks'
import { notifyError, notifySuccess } from '../telegram'

const sortOptions = [
  { value: 'added' as const, label: 'Новые' },
  { value: 'title' as const, label: 'А–Я' },
]

const texts: Record<GameStatus, { empty: string; moveLabel: string; moveTo: GameStatus }> = {
  collection: {
    empty: 'Коллекция пуста. Добавляйте игры кнопкой «➕ В коллекцию» под раздачей в чате или во вкладке «Раздачи».',
    moveLabel: '🚫 В игнор',
    moveTo: 'ignored',
  },
  ignored: {
    empty: 'Здесь игры, о которых бот не напоминает. Пока таких нет.',
    moveLabel: '✅ В коллекцию',
    moveTo: 'collection',
  },
}

/** «Коллекция» и «Игнор» (DESIGN.md §4.3): поиск, сортировка, перенос между списками и удаление. */
export function MyGamesScreen({ api, status, timeZone }: { api: Api; status: GameStatus; timeZone: string }) {
  const [search, setSearch] = useState('')
  const [sort, setSort] = useState<MyGamesSort>('added')
  const [games, setGames] = useState<MyGame[] | null>(null)
  const [error, setError] = useState<ErrorText | null>(null)
  const [busyId, setBusyId] = useState<string | null>(null)
  const query = useDebounced(search)

  useEffect(() => {
    let stale = false
    api
      .myGames(status, sort, query)
      .then((result) => {
        if (!stale) {
          setGames(result)
          setError(null)
        }
      })
      .catch((reason: unknown) => {
        if (!stale) {
          setError(describeError(reason))
        }
      })
    return () => {
      stale = true
    }
  }, [api, status, sort, query])

  // Игра уходит из этого списка в любом случае: перенос или удаление.
  async function act(game: MyGame, action: () => Promise<void>) {
    setBusyId(game.id)
    try {
      await action()
      setGames((current) => current?.filter((item) => item.id !== game.id) ?? null)
      notifySuccess()
    } catch (reason) {
      setError(describeError(reason))
      notifyError()
    } finally {
      setBusyId(null)
    }
  }

  const { empty, moveLabel, moveTo } = texts[status]

  return (
    <section className="screen">
      <div className="toolbar">
        <SearchBar value={search} onChange={setSearch} />
        <Segmented options={sortOptions} value={sort} onChange={setSort} />
      </div>

      {error && <ErrorNotice error={error} />}
      {!error && games === null && <Loading />}
      {!error && games?.length === 0 && <Notice emoji="🗂️" title={query ? 'Ничего не найдено' : empty} />}

      {games?.map((game) => (
        <GameCard
          key={game.id}
          title={game.title}
          imageUrl={game.imageUrl}
          storeUrl={game.storeUrl}
          busy={busyId === game.id}
          actions={[
            { label: moveLabel, onClick: () => act(game, () => api.setStatus(game.id, moveTo)) },
            { label: 'Удалить', kind: 'danger', onClick: () => act(game, () => api.clearStatus(game.id)) },
          ]}
        >
          Добавлено {formatDate(game.addedAt, timeZone)} · {sourceLabels[game.source]}
        </GameCard>
      ))}
    </section>
  )
}
