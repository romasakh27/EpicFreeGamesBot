// Клиент API Mini App (DESIGN.md §7.3). Адрес API (домен ngrok) задаётся при сборке: VITE_API_BASE_URL.
// Пусто — тот же origin (локальная разработка через прокси Vite).

export type GameStatus = 'collection' | 'ignored'
export type GameSource = 'giveaway' | 'import' | 'catalog'
export type MyGamesSort = 'added' | 'title'
export type Role = 'user' | 'admin' | 'owner'

export interface Me {
  id: string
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

// Excel (DESIGN.md §4.5)

export interface ImportReport {
  added: number
  alreadyHad: number
  failed: number
  errors: { row: number; reason: string }[]
}

// Админ-панель (DESIGN.md §4.4)

export type UserStatus = 'pending' | 'approved' | 'rejected' | 'blocked'

export interface AdminUser {
  id: string
  telegramId: number
  name: string
  username: string | null
  role: Role
  status: UserStatus
  notificationsEnabled: boolean
  createdAt: string
  statusChangedAt: string
  collectionCount: number
  ignoredCount: number
}

export interface EpicCheckRun {
  startedAt: string
  finishedAt: string
  success: boolean
  giveawaysFound: number
  newGiveaways: number
  error: string | null
}

export interface BotStatus {
  version: string
  startedAt: string
  schedulerEnabled: boolean
  checkRunning: boolean
  epicCheckIntervalMinutes: number
  nextCheckAt: string | null
  lastCheck: EpicCheckRun | null
  recentErrors: EpicCheckRun[]
  counts: {
    pendingUsers: number
    approvedUsers: number
    rejectedUsers: number
    blockedUsers: number
    games: number
    giveaways: number
    activeGiveaways: number
  }
}

export interface Settings {
  epicCheckIntervalMinutes: number
  epicCountry: string
  epicLocale: string
  timeZoneId: string
  registrationOpen: boolean
  maintenanceMode: boolean
}

export interface SavedSettings extends Settings {
  updatedAt: string
}

/** Ошибка API: status = 0 — сеть или сервер недоступен; fields — ошибки проверки по полям (400). */
export class ApiError extends Error {
  readonly status: number
  readonly fields: Record<string, string[]>

  constructor(status: number, message: string, fields: Record<string, string[]> = {}) {
    super(message)
    this.status = status
    this.fields = fields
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
    // FormData (загрузка файла): Content-Type с границей multipart выставит сам браузер.
    const isForm = body instanceof FormData
    if (body !== undefined && !isForm) {
      headers['Content-Type'] = 'application/json'
    }

    let response: Response
    try {
      response = await fetch(baseUrl + path, {
        method,
        headers,
        body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
      })
    } catch {
      throw new ApiError(0, 'Сервер недоступен')
    }

    if (!response.ok) {
      const problem = await readProblem(response)
      throw new ApiError(response.status, problem.message, problem.fields)
    }

    return (response.status === 204 || response.status === 202 ? undefined : await response.json()) as T
  }

  return {
    me: () => request<Me>('GET', '/api/me'),
    setNotifications: (enabled: boolean) => request<void>('PATCH', '/api/me/notifications', { enabled }),
    myGames: (status: GameStatus, sort: MyGamesSort, q: string) =>
      request<MyGame[]>('GET', `/api/my/games?${query({ status, sort, q })}`),
    setStatus: (gameId: string, status: GameStatus) => request<void>('PUT', `/api/my/games/${gameId}`, { status }),
    clearStatus: (gameId: string) => request<void>('DELETE', `/api/my/games/${gameId}`),
    catalog: (q: string, page: number) => request<CatalogPage>('GET', `/api/giveaways?${query({ q, page: String(page) })}`),

    excel: {
      sendTemplate: () => request<void>('POST', '/api/excel/template'),
      sendExport: () => request<void>('POST', '/api/excel/export'),
      importFile: (file: File) => {
        const form = new FormData()
        form.append('file', file)
        return request<ImportReport>('POST', '/api/excel/import', form)
      },
    },

    admin: {
      users: (status?: UserStatus) =>
        request<AdminUser[]>('GET', `/api/admin/users?${query({ status: status ?? '' })}`),
      setUserStatus: (userId: string, status: Exclude<UserStatus, 'pending'>) =>
        request<void>('PATCH', `/api/admin/users/${userId}/status`, { status }),
      setUserRole: (userId: string, role: Exclude<Role, 'owner'>) =>
        request<void>('PATCH', `/api/admin/users/${userId}/role`, { role }),
      status: () => request<BotStatus>('GET', '/api/admin/status'),
      checkEpicNow: () => request<void>('POST', '/api/admin/epic-check'),
      settings: () => request<SavedSettings>('GET', '/api/admin/settings'),
      saveSettings: (settings: Settings) => request<SavedSettings>('PUT', '/api/admin/settings', settings),
    },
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

async function readProblem(response: Response): Promise<{ message: string; fields: Record<string, string[]> }> {
  const fallback = response.status === 403 ? 'Недостаточно прав.' : `Ошибка ${response.status}`
  try {
    const problem = (await response.json()) as { detail?: string; title?: string; errors?: Record<string, string[]> }
    const fields = problem.errors ?? {}
    const firstField = Object.values(fields)[0]?.[0]
    return { message: problem.detail ?? firstField ?? problem.title ?? fallback, fields }
  } catch {
    return { message: fallback, fields: {} }
  }
}
