import {
  bindMiniAppCssVars,
  bindThemeParamsCssVars,
  bindViewportCssVars,
  expandViewport,
  hapticFeedbackNotificationOccurred,
  init,
  isTMA,
  miniAppReady,
  mountMiniAppSync,
  mountThemeParamsSync,
  mountViewport,
  openLink,
  retrieveRawInitData,
  showPopup,
} from '@telegram-apps/sdk-react'

/**
 * Запуск SDK Telegram Mini Apps: тема Telegram в CSS-переменных (--tg-theme-*), сигнал «готово»,
 * развернуть на весь экран.
 * @returns сырой initData для заголовка Authorization или undefined вне Telegram.
 */
export function initTelegram(): string | undefined {
  if (!isTMA()) {
    return undefined
  }

  init()
  mountThemeParamsSync.ifAvailable()
  bindThemeParamsCssVars.ifAvailable()
  mountMiniAppSync.ifAvailable()
  bindMiniAppCssVars.ifAvailable()
  miniAppReady.ifAvailable()

  const [mounting, promise] = mountViewport.ifAvailable()
  if (mounting) {
    promise
      .then(() => {
        bindViewportCssVars.ifAvailable()
        expandViewport.ifAvailable()
      })
      .catch(() => {
        // Без viewport приложение работает, просто не развернётся.
      })
  }

  try {
    return retrieveRawInitData()
  } catch {
    return undefined
  }
}

/** Ссылка на магазин: внутри Telegram — во внешнем браузере, иначе — в новой вкладке. */
export function openExternal(url: string) {
  const [opened] = openLink.ifAvailable(url)
  if (!opened) {
    window.open(url, '_blank', 'noopener')
  }
}

export function notifySuccess() {
  hapticFeedbackNotificationOccurred.ifAvailable('success')
}

export function notifyError() {
  hapticFeedbackNotificationOccurred.ifAvailable('error')
}

/**
 * Подтверждение опасного действия: нативное окно Telegram, вне Telegram — window.confirm.
 * @returns true, если пользователь нажал кнопку действия.
 */
export async function confirmAction(message: string, action: string): Promise<boolean> {
  const [shown, result] = showPopup.ifAvailable({
    message,
    buttons: [
      { id: 'confirm', type: 'destructive', text: action },
      { id: 'cancel', type: 'cancel' },
    ],
  })
  if (shown) {
    try {
      return (await result) === 'confirm'
    } catch {
      return false
    }
  }

  return window.confirm(message)
}
