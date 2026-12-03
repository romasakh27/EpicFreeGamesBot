import { useCallback, useEffect, useState } from 'react'
import type { AdminUser, Api, Me, UserStatus } from '../../api'
import { Badge, type CardAction, ErrorNotice, Loading, Notice, Segmented, type SegmentOption } from '../../components'
import { describeActionError, describeError, type ErrorText } from '../../errors'
import { formatDate } from '../../format'
import { confirmAction, notifyError, notifySuccess } from '../../telegram'

type Filter = 'all' | Exclude<UserStatus, 'pending'>

const filters: SegmentOption<Filter>[] = [
  { value: 'all', label: 'Все' },
  { value: 'approved', label: 'Одобрены' },
  { value: 'blocked', label: 'Заблок.' },
  { value: 'rejected', label: 'Отклонены' },
]

const statusLabels: Record<UserStatus, string> = {
  pending: 'Заявка',
  approved: 'Одобрен',
  rejected: 'Отклонён',
  blocked: 'Заблокирован',
}

/**
 * Заявки (только Pending) или все пользователи (DESIGN.md §4.4). Действия — по статусу (§3.2);
 * роль Admin выдаёт и снимает только Owner (§3.1). Над собой и над Owner действий нет (§6.2).
 */
export function UsersSection({ api, me, onlyRequests = false }: { api: Api; me: Me; onlyRequests?: boolean }) {
  const [filter, setFilter] = useState<Filter>('all')
  const [users, setUsers] = useState<AdminUser[] | null>(null)
  const [error, setError] = useState<ErrorText | null>(null)
  const [busyId, setBusyId] = useState<string | null>(null)

  const status = onlyRequests ? 'pending' : filter === 'all' ? undefined : filter
  const load = useCallback(() => api.admin.users(status), [api, status])

  useEffect(() => {
    let stale = false
    load()
      .then((list) => {
        if (!stale) {
          setUsers(list)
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
  }, [load])

  async function run(user: AdminUser, action: () => Promise<void>, confirmation?: [message: string, button: string]) {
    if (confirmation && !(await confirmAction(...confirmation))) {
      return
    }

    setBusyId(user.id)
    try {
      await action()
      setUsers(await load())
      setError(null)
      notifySuccess()
    } catch (reason) {
      setError(describeActionError(reason))
      notifyError()
    } finally {
      setBusyId(null)
    }
  }

  function actionsFor(user: AdminUser): CardAction[] {
    if (user.id === me.id || user.role === 'owner') {
      return []
    }

    const name = displayName(user)
    const approve: CardAction = {
      label: '✅ Одобрить',
      kind: 'primary',
      onClick: () => run(user, () => api.admin.setUserStatus(user.id, 'approved')),
    }
    const reject: CardAction = {
      label: '❌ Отклонить',
      kind: 'danger',
      onClick: () =>
        run(user, () => api.admin.setUserStatus(user.id, 'rejected'), [`Отклонить заявку ${name}?`, 'Отклонить']),
    }
    const block: CardAction = {
      label: '⛔ Заблокировать',
      kind: 'danger',
      onClick: () =>
        run(user, () => api.admin.setUserStatus(user.id, 'blocked'), [
          `Заблокировать ${name}? Бот и Mini App перестанут ему отвечать.`,
          'Заблокировать',
        ]),
    }
    const unblock: CardAction = {
      label: '🔓 Разблокировать',
      kind: 'primary',
      onClick: () => run(user, () => api.admin.setUserStatus(user.id, 'approved')),
    }

    const actions: CardAction[] = {
      pending: [approve, reject],
      approved: [block],
      rejected: [approve, block],
      blocked: [unblock],
    }[user.status]

    if (me.role === 'owner') {
      if (user.role === 'admin') {
        actions.push({
          label: 'Снять админа',
          onClick: () => run(user, () => api.admin.setUserRole(user.id, 'user'), [`Снять роль администратора с ${name}?`, 'Снять']),
        })
      } else if (user.status === 'approved') {
        actions.push({
          label: '🛡 Сделать админом',
          onClick: () =>
            run(user, () => api.admin.setUserRole(user.id, 'admin'), [
              `Сделать ${name} администратором? Он сможет одобрять заявки и блокировать пользователей.`,
              'Сделать админом',
            ]),
        })
      }
    }

    return actions
  }

  return (
    <>
      {!onlyRequests && <Segmented options={filters} value={filter} onChange={setFilter} />}

      {error && <ErrorNotice error={error} />}
      {!error && users === null && <Loading />}
      {users?.length === 0 && (
        <Notice
          emoji={onlyRequests ? '📭' : '👥'}
          title={onlyRequests ? 'Новых заявок нет' : 'Никого нет'}
          text={onlyRequests ? 'Заявки приходят и сюда, и сообщением в чат с кнопками.' : undefined}
        />
      )}

      {users?.map((user) => (
        <UserCard key={user.id} user={user} timeZone={me.timeZone} actions={actionsFor(user)} busy={busyId === user.id} isMe={user.id === me.id} />
      ))}
    </>
  )
}

function UserCard({
  user,
  timeZone,
  actions,
  busy,
  isMe,
}: {
  user: AdminUser
  timeZone: string
  actions: CardAction[]
  busy: boolean
  isMe: boolean
}) {
  return (
    <article className="section user-card">
      <div className="user-name">
        {user.name}
        {isMe && <span className="hint"> (вы)</span>}
      </div>
      <div className="hint">
        {user.username ? `@${user.username} · ` : ''}id {user.telegramId}
      </div>
      <div className="badges">
        {user.role === 'owner' && <Badge tone="accent">👑 Владелец</Badge>}
        {user.role === 'admin' && <Badge tone="accent">🛡 Админ</Badge>}
        <Badge tone={user.status === 'approved' ? 'success' : 'neutral'}>{statusLabels[user.status]}</Badge>
        {user.status === 'approved' && !user.notificationsEnabled && <Badge>🔕 Уведомления выкл.</Badge>}
      </div>
      <div className="card-meta">
        <div>
          {user.status === 'pending' ? 'Заявка от' : 'С нами с'} {formatDate(user.createdAt, timeZone)}
          {user.status !== 'pending' && user.status !== 'approved' && ` · ${statusLabels[user.status].toLowerCase()} ${formatDate(user.statusChangedAt, timeZone)}`}
        </div>
        {(user.collectionCount > 0 || user.ignoredCount > 0) && (
          <div>
            Коллекция: {user.collectionCount} · Игнор: {user.ignoredCount}
          </div>
        )}
      </div>
      {actions.length > 0 && (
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
      )}
    </article>
  )
}

function displayName(user: AdminUser) {
  return user.username ? `@${user.username}` : user.name
}
