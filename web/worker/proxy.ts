export interface ProxyEnv {
  API_ORIGIN: string
  PROXY_SECRET?: string
}

/** Rewrites a browser request into one the API accepts. Overwrites any forwarded headers a client sent. */
export function toApiRequest(request: Request, env: ProxyEnv): Request {
  const url = new URL(request.url)
  // Set the parts separately: resolving "//evil.example" as a relative URL would change the host.
  const target = new URL(env.API_ORIGIN)
  target.pathname = url.pathname
  target.search = url.search

  const proxied = new Request(target, new Request(request, { redirect: 'manual' }))
  proxied.headers.set('X-Proxy-Secret', env.PROXY_SECRET ?? '')
  proxied.headers.set('X-Forwarded-Host', url.host)
  proxied.headers.set('X-Client-IP', request.headers.get('CF-Connecting-IP') ?? '')
  return proxied
}
