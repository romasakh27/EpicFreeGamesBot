/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** Адрес API (домен ngrok), задаётся при сборке. Пусто — тот же origin. */
  readonly VITE_API_BASE_URL?: string
}

interface ImportMeta {
  readonly env: ImportMetaEnv
}
