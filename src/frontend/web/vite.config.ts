import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// Proxy all API/hub calls through Vite so Windows browsers work via WSL2 IP
export default defineConfig({
  plugins: [react()],
  server: {
    proxy: {
      '/api':   { target: 'http://localhost:5000', changeOrigin: true },
      '/hubs':  { target: 'http://localhost:5002', changeOrigin: true, ws: true },
      '/sim':   { target: 'http://localhost:5006', changeOrigin: true,
                  rewrite: (path) => path.replace(/^\/sim/, '/api/simulation') },
      // Health check proxies for each service (admin dashboard)
      '/health/5001': { target: 'http://localhost:5001', changeOrigin: true,
                        rewrite: (path) => path.replace(/^\/health\/\d+/, '/health/live') },
      '/health/5002': { target: 'http://localhost:5002', changeOrigin: true,
                        rewrite: (path) => path.replace(/^\/health\/\d+/, '/health/live') },
      '/health/5003': { target: 'http://localhost:5003', changeOrigin: true,
                        rewrite: (path) => path.replace(/^\/health\/\d+/, '/health/live') },
      '/health/5004': { target: 'http://localhost:5004', changeOrigin: true,
                        rewrite: (path) => path.replace(/^\/health\/\d+/, '/health/live') },
      '/health/5005': { target: 'http://localhost:5005', changeOrigin: true,
                        rewrite: (path) => path.replace(/^\/health\/\d+/, '/health/live') },
      '/health/5006': { target: 'http://localhost:5006', changeOrigin: true,
                        rewrite: (path) => path.replace(/^\/health\/\d+/, '/health/live') },
    },
  },
})
