import { type ReactNode, useCallback, useEffect, useRef, useState } from 'react'
import type { Api, BotStatus, EpicCheckRun } from '../../api'
import { ErrorNotice, Loading } from '../../components'
import { describeActionError, describeError, type ErrorText } from '../../errors'
import { formatDateTime, formatInterval } from '../../format'
import { notifyError, notifySuccess } from '../../telegram'

/** Через сколько перечитать статус после «Проверить Epic сейчас» — проверка обычно занимает секунды. */
const RefreshAfterCheckMs = 5000

/** «Статус бота» (DESIGN.md §4.4): проверки Epic, ошибки, счётчики, версия и «Проверить Epic сейчас». */
export function BotStatusSection({ api, timeZone }: { api: Api; timeZone: string }) {
  const [status, setStatus] = useState<BotStatus | null>(null)
  const [error, setError] = useState<ErrorText | null>(null)
  const [checking, setChecking] = useState(false)
  const timer = useRef<ReturnType<typeof setTimeout> | undefined>(undefined)

  const refresh = useCallback(
    () =>
      api.admin.status().then(
        (value) => {
          setStatus(value)
          setError(null)
        },
        (reason: unknown) => setError(describeError(reason)),
      ),
    [api],
  )

  useEffect(() => {
    void refresh()
    return () => clearTimeout(timer.current)
  }, [refresh])

  async function checkNow() {
    setChecking(true)
    try {
      await api.admin.checkEpicNow()
      notifySuccess()
      timer.current = setTimeout(() => {
        void refresh().finally(() => setChecking(false))
      }, RefreshAfterCheckMs)
    } catch (reason) {
      setError(describeActionError(reason))
      notifyError()
      setChecking(false)
    }
  }

  if (!status) {
    return error ? <ErrorNotice error={error} /> : <Loading />
  }

  const { counts } = status

  return (
    <>
      {error && <ErrorNotice error={error} />}

      <div className="section">
        <div className="section-title">Проверка Epic</div>
        {status.lastCheck ? <CheckLine run={status.lastCheck} timeZone={timeZone} /> : <div className="hint">Проверок ещё не было</div>}
        <Row label="Интервал">{formatInterval(status.epicCheckIntervalMinutes)}</Row>
        <Row label="Следующая">
          {status.checkRunning
            ? 'идёт сейчас…'
            : status.nextCheckAt
              ? formatDateTime(status.nextCheckAt, timeZone)
              : status.schedulerEnabled
                ? '—'
                : 'планировщик выключен'}
        </Row>
        <div className="card-actions">
          <button type="button" className="btn btn-primary" disabled={checking || !status.schedulerEnabled} onClick={checkNow}>
            {checking ? 'Проверяю…' : '🔄 Проверить Epic сейчас'}
          </button>
          <button type="button" className="btn btn-secondary" disabled={checking} onClick={() => void refresh()}>
            Обновить
          </button>
        </div>
      </div>

      {status.recentErrors.length > 0 && (
        <div className="section">
          <div className="section-title">Последние ошибки</div>
          {status.recentErrors.map((run) => (
            <div key={run.startedAt} className="status-error">
              <span className="hint">{formatDateTime(run.startedAt, timeZone)}</span>
              <span>{run.error ?? 'без описания'}</span>
            </div>
          ))}
        </div>
      )}

      <div className="section">
        <div className="section-title">Пользователи и раздачи</div>
        <Row label="Одобрены">{counts.approvedUsers}</Row>
        <Row label="Заявки">{counts.pendingUsers}</Row>
        <Row label="Заблокированы / отклонены">
          {counts.blockedUsers} / {counts.rejectedUsers}
        </Row>
        <Row label="Раздачи (сейчас)">
          {counts.giveaways} ({counts.activeGiveaways})
        </Row>
        <Row label="Игр в каталоге раздач">{counts.games}</Row>
      </div>

      <div className="section">
        <div className="section-title">Приложение</div>
        <Row label="Версия">{status.version}</Row>
        <Row label="Запущено">{formatDateTime(status.startedAt, timeZone)}</Row>
      </div>
    </>
  )
}

function CheckLine({ run, timeZone }: { run: EpicCheckRun; timeZone: string }) {
  return (
    <Row label="Последняя">
      {formatDateTime(run.startedAt, timeZone)}{' '}
      {run.success ? `✅ раздач: ${run.giveawaysFound}, новых: ${run.newGiveaways}` : `⚠️ ${run.error ?? 'ошибка'}`}
    </Row>
  )
}

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="status-row">
      <span className="hint">{label}</span>
      <span>{children}</span>
    </div>
  )
}
