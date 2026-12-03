import { ApiError } from './api'

export interface ErrorText {
  title: string
  text: string
}

/** Понятный текст ошибки API для пользователя. */
export function describeError(error: unknown): ErrorText {
  if (!(error instanceof ApiError)) {
    return { title: 'Что-то пошло не так', text: 'Попробуйте ещё раз.' }
  }

  switch (error.status) {
    case 0:
      return { title: 'Сервер недоступен', text: 'Попробуйте позже. Бот в чате при этом работает.' }
    case 401:
      return { title: 'Не удалось подтвердить вход', text: 'Закройте приложение и откройте его снова из меню бота.' }
    case 403:
      return { title: 'Нет доступа', text: 'Напишите боту /start и дождитесь одобрения администратора.' }
    case 503:
      return { title: 'Бот временно недоступен', text: 'Попробуйте позже.' }
    default:
      return { title: 'Ошибка', text: error.message }
  }
}

/** Ошибка действия (админ-панель, Excel): здесь важнее текст сервера («Недостаточно прав», «Нужен файл .xlsx»). */
export function describeActionError(error: unknown): ErrorText {
  if (error instanceof ApiError && [400, 403, 404, 409, 413].includes(error.status)) {
    return { title: 'Не получилось', text: error.message }
  }

  return describeError(error)
}
