import { useEffect, useState } from 'react'
import type { Api, CatalogGame, GameStatus } from '../api'
import { Badge, type CardAction, ErrorNotice, GameCard, Loading, Notice, SearchBar } from '../components'
import { describeError, type ErrorText } from '../errors'
import { formatPeriod } from '../format'
import { useDebounced } from '../hooks'
import { notifyError, notifySuccess } from '../telegram'

/** Сколько последних раздач игры показывать в карточке. */
const PeriodsShown = 3

interface CatalogState {
  items: CatalogGame[]
  page: number
  total: number
}

/** «Все раздачи» (DESIGN.md §4.3): игры, которые хоть раз раздавались, новые сверху, с моим статусом. */
export function CatalogScreen({ api, timeZone }: { api: Api; timeZone: string }) {
  const [search, setSearch] = useState('')
  const [state, setState] = useState<CatalogState | null>(null)
  const [error, setError] = useState<ErrorText | null>(null)
  const [busyId, setBusyId] = useState<string | null>(null)
  const [loadingMore, setLoadingMore] = useState(false)
  const query = useDebounced(search)

  useEffect(() => {
    let stale = false
    api
      .catalog(query, 1)
      .then((page) => {
        if (!stale) {
          setState({ items: page.items, page: 1, total: page.total })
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
  }, [api, query])

  async function loadMore() {
    if (!state) {
      return
    }

    setLoadingMore(true)
    try {
      const next = await api.catalog(query, state.page + 1)
      setState({
        items: [...state.items, ...next.items.filter((item) => !state.items.some((known) => known.id === item.id))],
        page: next.page,
        total: next.total,
      })
    } catch (reason) {
      setError(describeError(reason))
    } finally {
      setLoadingMore(false)
    }
  }

  async function changeStatus(game: CatalogGame, status: GameStatus | null) {
    setBusyId(game.id)
    try {
      await (status ? api.setStatus(game.id, status) : api.clearStatus(game.id))
      setState(
        (current) =>
          current && {
            ...current,
            items: current.items.map((item) => (item.id === game.id ? { ...item, myStatus: status } : item)),
          },
      )
      notifySuccess()
    } catch (reason) {
      setError(describeError(reason))
      notifyError()
    } finally {
      setBusyId(null)
    }
  }

  function actionsFor(game: CatalogGame): CardAction[] {
    const toCollection: CardAction = {
      label: '➕ В коллекцию',
      kind: 'primary',
      onClick: () => changeStatus(game, 'collection'),
    }
    const toIgnored: CardAction = { label: '🚫 Игнор', onClick: () => changeStatus(game, 'ignored') }
    const clear: CardAction = { label: '↩️ Убрать', onClick: () => changeStatus(game, null) }

    switch (game.myStatus) {
      case 'collection':
        return [toIgnored, clear]
      case 'ignored':
        return [toCollection, clear]
      default:
        return [toCollection, toIgnored]
    }
  }

  return (
    <section className="screen">
      <div className="toolbar">
        <SearchBar value={search} onChange={setSearch} />
      </div>

      {error && <ErrorNotice error={error} />}
      {!error && state === null && <Loading />}
      {!error && state?.items.length === 0 && (
        <Notice
          emoji="🎁"
          title={query ? 'Ничего не найдено' : 'Раздач пока нет'}
          text={query ? undefined : 'Здесь появятся все игры, которые раздавались с момента запуска бота.'}
        />
      )}

      {state?.items.map((game) => (
        <GameCard
          key={game.id}
          title={game.title}
          imageUrl={game.imageUrl}
          storeUrl={game.storeUrl}
          busy={busyId === game.id}
          actions={actionsFor(game)}
        >
          <div className="badges">
            {game.isActive && <Badge tone="accent">Бесплатно сейчас</Badge>}
            {game.myStatus === 'collection' && <Badge tone="success">✅ В коллекции</Badge>}
            {game.myStatus === 'ignored' && <Badge>🚫 Игнорируется</Badge>}
          </div>
          {game.giveaways.slice(0, PeriodsShown).map((period) => (
            <div key={period.startsAt}>{formatPeriod(period, timeZone)}</div>
          ))}
          {game.giveaways.length > PeriodsShown && <div>и ещё {game.giveaways.length - PeriodsShown}</div>}
        </GameCard>
      ))}

      {state && state.items.length < state.total && (
        <button type="button" className="btn btn-secondary more" disabled={loadingMore} onClick={loadMore}>
          {loadingMore ? 'Загрузка…' : 'Показать ещё'}
        </button>
      )}
    </section>
  )
}
