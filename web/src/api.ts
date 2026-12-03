// Клиент API Mini App (DESIGN.md §7.3). Адрес API (домен ngrok) задаётся при сборке: VITE_API_BASE_URL.
// Пусто — тот же origin (локальная разработка через прокси Vite).

export type GameStatus = 'collection' | 'ignored'
export type GameSource = 'giveaway' | 'import' | 'catalog'
export type MyGamesSort = 'added' | 'title'
export type Role = 'user' | 'admin' | 'owner'

export interface Me {
  name: string
  username: string | null
  role: Role
  notificationsEnabled: boolean
  timeZone: string
}

export interface MyGame {
  id: string
  title: string
  imageUrl: string | null
  storeUrl: string | null
  addedAt: string
  source: GameSource
}

export interface GiveawayPeriod {
  startsAt: string
  endsAt: string
}

export interface CatalogGame {
  id: string
  title: string
  imageUrl: string | null
  storeUrl: string | null
  giveaways: GiveawayPeriod[]
  isActive: boolean
  myStatus: GameStatus | null
}

export interface CatalogPage {
  items: CatalogGame[]
  page: number
  pageSize: number
  total: number
}

/** Ошибка API: status = 0 — сеть или сервер недоступен. */
export class ApiError extends Error {
  readonly status: number

  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

const baseUrl = (import.meta.env.VITE_API_BASE_URL ?? '').replace(/\/+$/, '')

export function createApi(initData: string) {
  async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
    const headers: Record<string, string> = {
      Authorization: `tma ${initData}`,
      // Бесплатный ngrok иначе отдаёт HTML-страницу с предупреждением вместо ответа API.
      'ngrok-skip-browser-warning': '1',
    }
    if (body !== undefined) {
      headers['Content-Type'] = 'application/json'
    }

    let response: Response
    try {
      response = await fetch(baseUrl + path, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
      })
    } catch {
      throw new ApiError(0, 'Сервер недоступен')
    }

    if (!response.ok) {
      throw new ApiError(response.status, await errorMessage(response))
    }

    return (response.status === 204 ? undefined : await response.json()) as T
  }

  return {
    me: () => request<Me>('GET', '/api/me'),
    setNotifications: (enabled: boolean) => request<void>('PATCH', '/api/me/notifications', { enabled }),
    myGames: (status: GameStatus, sort: MyGamesSort, q: string) =>
      request<MyGame[]>('GET', `/api/my/games?${query({ status, sort, q })}`),
    setStatus: (gameId: string, status: GameStatus) => request<void>('PUT', `/api/my/games/${gameId}`, { status }),
    clearStatus: (gameId: string) => request<void>('DELETE', `/api/my/games/${gameId}`),
    catalog: (q: string, page: number) => request<CatalogPage>('GET', `/api/giveaways?${query({ q, page: String(page) })}`),
  }
}

export type Api = ReturnType<typeof createApi>

function query(params: Record<string, string>) {
  const search = new URLSearchParams()
  for (const [key, value] of Object.entries(params)) {
    if (value.trim() !== '') {
      search.set(key, value.trim())
    }
  }
  return search.toString()
}

async function errorMessage(response: Response) {
  try {
    const problem = (await response.json()) as { detail?: string; title?: string }
    return problem.detail ?? problem.title ?? `Ошибка ${response.status}`
  } catch {
    return `Ошибка ${response.status}`
  }
}
