import { bindings, defineConfig } from 'cf/config'
import * as entrypoint from './worker/index.ts' with { type: 'cf-worker' }

export default defineConfig(({ mode }) => ({
  worker: {
    name: 'cueresolve',
    compatibilityDate: '2026-12-17',
    entrypoint,
    assets: {
      notFoundHandling: 'single-page-application',
      runWorkerFirst: ['/api/*', '/hubs/*'],
    },
    env: {
      API_ORIGIN: bindings.text(
        mode === 'development' ? 'http://localhost:5090' : 'https://cueresolve-api.onrender.com',
      ),
      PROXY_SECRET: bindings.secret(),
    },
    domains: ['cueresolve.garvitdubey.me'],
    // Calendar links carry their secret in the query, because calendar apps cannot send it any other way.
    observability: { enabled: true, redactQueryString: true },
  },
}))
