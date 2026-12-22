import { toApiRequest, type ProxyEnv } from './proxy.ts'

// Only /api/* and /hubs/* reach this Worker; everything else is served as static files.
export default {
  async fetch(request: Request, env: ProxyEnv): Promise<Response> {
    try {
      return await fetch(toApiRequest(request, env))
    } catch {
      return Response.json({ title: 'The server is not reachable right now.', status: 503 }, { status: 503 })
    }
  },
}
