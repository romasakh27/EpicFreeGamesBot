import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.tsx'
import { initTelegram } from './telegram.ts'

// SDK запускается один раз до первого рендера: тема и initData нужны сразу.
const initData = initTelegram()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App initData={initData} />
  </StrictMode>,
)
