import { type ReactNode, useEffect, useState } from 'react'
import { ApiError, type Api, type SavedSettings, type Settings } from '../../api'
import { ErrorNotice, Loading } from '../../components'
import { describeActionError, describeError, type ErrorText } from '../../errors'
import { formatInterval } from '../../format'
import { notifyError, notifySuccess } from '../../telegram'

/** Готовые интервалы проверки Epic, минуты (сервер принимает от 15 минут до 24 часов). */
const IntervalPresets = [15, 30, 60, 120, 180, 360, 720, 1440]

/**
 * Настройки бота (DESIGN.md §8.2) — только Owner. Применяются сразу: новый интервал перепланирует
 * проверку Epic без перезапуска.
 */
export function SettingsSection({ api }: { api: Api }) {
  const [saved, setSaved] = useState<SavedSettings | null>(null)
  const [form, setForm] = useState<Settings | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [error, setError] = useState<ErrorText | null>(null)
  const [busy, setBusy] = useState(false)
  const [justSaved, setJustSaved] = useState(false)

  useEffect(() => {
    api.admin.settings().then(
      (value) => {
        setSaved(value)
        setForm(toForm(value))
      },
      (reason: unknown) => setError(describeError(reason)),
    )
  }, [api])

  if (!form || !saved) {
    return error ? <ErrorNotice error={error} /> : <Loading />
  }

  const dirty = JSON.stringify(form) !== JSON.stringify(toForm(saved))
  const intervals = IntervalPresets.includes(form.epicCheckIntervalMinutes)
    ? IntervalPresets
    : [...IntervalPresets, form.epicCheckIntervalMinutes].sort((a, b) => a - b)

  function update<K extends keyof Settings>(key: K, value: Settings[K]) {
    setForm((current) => current && { ...current, [key]: value })
    setJustSaved(false)
  }

  async function save() {
    if (!form) {
      return
    }

    setBusy(true)
    try {
      const value = await api.admin.saveSettings(form)
      setSaved(value)
      setForm(toForm(value))
      setFieldErrors({})
      setError(null)
      setJustSaved(true)
      notifySuccess()
    } catch (reason) {
      if (reason instanceof ApiError && reason.status === 400 && Object.keys(reason.fields).length > 0) {
        setFieldErrors(reason.fields)
        setError(null)
      } else {
        setError(describeActionError(reason))
      }
      notifyError()
    } finally {
      setBusy(false)
    }
  }

  return (
    <>
      <div className="section form">
        <div className="section-title">Проверка Epic</div>
        <Field label="Интервал проверки" error={fieldErrors.epicCheckInterval}>
          <select
            className="input"
            value={form.epicCheckIntervalMinutes}
            onChange={(event) => update('epicCheckIntervalMinutes', Number(event.target.value))}
          >
            {intervals.map((minutes) => (
              <option key={minutes} value={minutes}>
                {formatInterval(minutes)}
              </option>
            ))}
          </select>
        </Field>
        <Field label="Страна (регион цен)" error={fieldErrors.epicCountry}>
          <input
            className="input"
            value={form.epicCountry}
            maxLength={2}
            autoCapitalize="characters"
            onChange={(event) => update('epicCountry', event.target.value.toUpperCase())}
          />
        </Field>
        <Field label="Язык магазина" error={fieldErrors.epicLocale}>
          <input className="input" value={form.epicLocale} onChange={(event) => update('epicLocale', event.target.value)} />
        </Field>
        <Field label="Часовой пояс дат" error={fieldErrors.timeZoneId}>
          <input className="input" value={form.timeZoneId} onChange={(event) => update('timeZoneId', event.target.value)} />
        </Field>
      </div>

      <div className="section form">
        <Switch
          title="Приём заявок"
          hint="Выключено — новым людям бот отвечает «Приём заявок закрыт»."
          checked={form.registrationOpen}
          onChange={(value) => update('registrationOpen', value)}
        />
        <Switch
          title="Режим обслуживания"
          hint="Бот и Mini App отвечают «временно недоступен» всем, кроме админов."
          checked={form.maintenanceMode}
          onChange={(value) => update('maintenanceMode', value)}
        />
      </div>

      {error && <ErrorNotice error={error} />}

      <button type="button" className="btn btn-primary save" disabled={!dirty || busy} onClick={save}>
        {busy ? 'Сохраняю…' : 'Сохранить'}
      </button>
      {justSaved && !dirty && <div className="hint center">Сохранено. Новые настройки уже действуют.</div>}
    </>
  )
}

function toForm(settings: SavedSettings): Settings {
  return {
    epicCheckIntervalMinutes: settings.epicCheckIntervalMinutes,
    epicCountry: settings.epicCountry,
    epicLocale: settings.epicLocale,
    timeZoneId: settings.timeZoneId,
    registrationOpen: settings.registrationOpen,
    maintenanceMode: settings.maintenanceMode,
  }
}

function Field({ label, error, children }: { label: string; error?: string[]; children: ReactNode }) {
  return (
    <label className="field">
      <span className="hint">{label}</span>
      {children}
      {error && <span className="field-error">{error[0]}</span>}
    </label>
  )
}

function Switch({
  title,
  hint,
  checked,
  onChange,
}: {
  title: string
  hint: string
  checked: boolean
  onChange: (value: boolean) => void
}) {
  return (
    <label className="switch-row">
      <span>
        <span className="switch-title">{title}</span>
        <span className="hint">{hint}</span>
      </span>
      <input
        type="checkbox"
        role="switch"
        className="switch"
        checked={checked}
        onChange={(event) => onChange(event.target.checked)}
      />
    </label>
  )
}
