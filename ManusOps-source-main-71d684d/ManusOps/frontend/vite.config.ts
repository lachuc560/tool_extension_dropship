import { defineConfig } from 'vitest/config'
import react from '@vitejs/plugin-react'

export default defineConfig({
  plugins: [react()],
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    css: true,
  },
  build: {
    rolldownOptions: {
      output: {
        codeSplitting: {
          groups: [
            {
              name: 'react-vendor',
              test: /node_modules[\\/](?:react|react-dom|react-router|scheduler)/,
              priority: 30,
            },
            {
              name: 'ui-vendor',
              test: /node_modules[\\/](?:antd|@ant-design|@rc-component|rc-)/,
              priority: 20,
              maxSize: 300 * 1024,
            },
            {
              name: 'data-vendor',
              test: /node_modules[\\/](?:@tanstack|@microsoft|axios)/,
              priority: 10,
            },
          ],
        },
      },
    },
  },
  server: {
    host: '127.0.0.1',
    port: 5173,
    strictPort: true,
    proxy: {
      '/api': 'http://localhost:5080',
      '/health': 'http://localhost:5080',
      '/media': 'http://localhost:5080', // ảnh AI Studio (mockup, template, thư viện ảnh) do api phục vụ
      '/hubs': { target: 'http://localhost:5080', ws: true },
    },
  },
})
