import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  // Сайт проекта на GitHub Pages: https://<логин>.github.io/EpicFreeGamesBot/
  base: '/EpicFreeGamesBot/',
  server: {
    // Локально: npm run dev, API — dotnet run на :5010 (тот же origin, CORS не нужен).
    proxy: { '/api': 'http://localhost:5010' },
  },
})
