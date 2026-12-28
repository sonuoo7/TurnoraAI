import { mergeConfig } from 'vite'
import app from '../vite.config'

export default mergeConfig(app, {
  server: { port: 15173, proxy: { '/api/v1': 'http://localhost:15000' } },
})
