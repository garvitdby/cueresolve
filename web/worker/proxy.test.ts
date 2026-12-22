import { expect, test } from 'vitest'
import { toApiRequest } from './proxy'

const env = { API_ORIGIN: 'https://api.example', PROXY_SECRET: 's3cret' }

test('keeps path, query, method and body', async () => {
  const out = toApiRequest(
    new Request('https://app.example/api/venues?x=1', { method: 'POST', body: 'hi' }),
    env,
  )
  expect(out.url).toBe('https://api.example/api/venues?x=1')
  expect(out.method).toBe('POST')
  expect(await out.text()).toBe('hi')
  expect(out.redirect).toBe('manual')
})

test('overwrites headers a client tries to forge', () => {
  const out = toApiRequest(
    new Request('https://app.example/api/status', {
      headers: { 'X-Proxy-Secret': 'guess', 'X-Forwarded-Host': 'evil.example', 'X-Client-IP': '1.1.1.1' },
    }),
    env,
  )
  expect(out.headers.get('X-Proxy-Secret')).toBe('s3cret')
  expect(out.headers.get('X-Forwarded-Host')).toBe('app.example')
  expect(out.headers.get('X-Client-IP')).toBe('')
})

test('a protocol-relative path cannot redirect the proxy to another host', () => {
  const out = toApiRequest(new Request('https://app.example//evil.example/api/x'), env)
  expect(new URL(out.url).host).toBe('api.example')
})
