import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  test: { environment: 'jsdom', environmentOptions: { jsdom: { url: 'http://localhost' } }, include: ['src/**/*.test.{ts,tsx}'] },
  server: {
    host: '127.0.0.1',
    proxy: { '/api': { target: process.env.ROTAM_API_URL || 'http://localhost:5080', changeOrigin: true } },
  },
})
