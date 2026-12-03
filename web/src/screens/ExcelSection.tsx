import { useRef, useState } from 'react'
import type { Api, ImportReport } from '../api'
import { ErrorNotice } from '../components'
import { describeActionError, type ErrorText } from '../errors'
import { notifyError, notifySuccess } from '../telegram'

/** Сколько ошибок импорта показывать списком. */
const ErrorsShown = 50

type Busy = 'template' | 'export' | 'import' | null

/**
 * Excel (DESIGN.md §4.5): шаблон и экспорт приходят файлом в чат с ботом, импорт — загрузкой файла здесь.
 * Импорт ничего не перезаписывает: игры со статусом пропускаются.
 */
export function ExcelSection({ api }: { api: Api }) {
  const [busy, setBusy] = useState<Busy>(null)
  const [sent, setSent] = useState<string | null>(null)
  const [report, setReport] = useState<ImportReport | null>(null)
  const [error, setError] = useState<ErrorText | null>(null)
  const fileInput = useRef<HTMLInputElement>(null)

  async function run(kind: Exclude<Busy, null>, action: () => Promise<void>) {
    setBusy(kind)
    setError(null)
    setSent(null)
    try {
      await action()
      notifySuccess()
    } catch (reason) {
      setError(describeActionError(reason))
      notifyError()
    } finally {
      setBusy(null)
    }
  }

  function upload(file: File | undefined) {
    if (!file) {
      return
    }

    setReport(null)
    void run('import', async () => setReport(await api.excel.importFile(file)))
    if (fileInput.current) {
      fileInput.current.value = ''
    }
  }

  return (
    <div className="section">
      <div className="section-title">Excel</div>
      <div className="hint">Перенос коллекции из таблицы и обратно. Шаблон и экспорт приходят файлом в чат с ботом.</div>

      <div className="card-actions">
        <button
          type="button"
          className="btn btn-secondary"
          disabled={busy !== null}
          onClick={() => run('template', async () => {
            await api.excel.sendTemplate()
            setSent('Шаблон отправлен в чат с ботом.')
          })}
        >
          {busy === 'template' ? 'Отправляю…' : '📄 Шаблон в чат'}
        </button>
        <button
          type="button"
          className="btn btn-primary"
          disabled={busy !== null}
          onClick={() => fileInput.current?.click()}
        >
          {busy === 'import' ? 'Загружаю…' : '📥 Загрузить файл'}
        </button>
        <button
          type="button"
          className="btn btn-secondary"
          disabled={busy !== null}
          onClick={() => run('export', async () => {
            await api.excel.sendExport()
            setSent('Экспорт отправлен в чат с ботом.')
          })}
        >
          {busy === 'export' ? 'Отправляю…' : '📤 Экспорт в чат'}
        </button>
      </div>
      <input
        ref={fileInput}
        type="file"
        accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        hidden
        onChange={(event) => upload(event.target.files?.[0])}
      />

      {sent && <div className="hint">{sent}</div>}
      {error && <ErrorNotice error={error} />}
      {report && <ImportReportView report={report} />}
    </div>
  )
}

function ImportReportView({ report }: { report: ImportReport }) {
  return (
    <div className="import-report">
      <div>
        Добавлено <b>{report.added}</b>, уже было <b>{report.alreadyHad}</b>, ошибок <b>{report.failed}</b>
      </div>
      {report.errors.length > 0 && (
        <ul className="import-errors">
          {report.errors.slice(0, ErrorsShown).map((error) => (
            <li key={error.row}>
              Строка {error.row}: {error.reason}
            </li>
          ))}
          {report.errors.length > ErrorsShown && <li>и ещё {report.errors.length - ErrorsShown}</li>}
        </ul>
      )}
    </div>
  )
}
