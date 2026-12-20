/**
 * @file Same-origin requests to Sunshine. Credentials stay in the browser.
 */
import { equalOptions, writable } from './model.js'

/** @brief Make one bounded request, retrying only an explicit pre-mutation CSRF rejection. */
export async function api(path, method = 'GET', data, token = '') {
  const headers = { Accept: path === 'logs' ? 'text/plain' : 'application/json' }
  if (data !== undefined) headers['Content-Type'] = 'application/json'
  if (token) headers['X-CSRF-Token'] = token
  const controller = new AbortController()
  const timer = setTimeout(() => controller.abort(), path === 'pin' && method === 'POST' ? 30000 : 8000)
  try {
    const response = await fetch('/api/' + path, {
      method, headers, body: JSON.stringify(data), credentials: 'same-origin',
      cache: 'no-store', redirect: 'error', signal: controller.signal,
    })
    if (response.status === 401) throw new Error('Sign in again to continue.')
    if (response.status === 403) throw new Error('Open Suncat on the host PC to continue.')
    if (response.ok && path === 'logs') return await response.text()
    if (response.ok && path === 'restart') return
    const body = await response.json().catch(() => null)
    if (method !== 'GET' && !token && response.status === 400 &&
        ['Missing CSRF token', 'Invalid CSRF token', 'CSRF token expired'].includes(body?.error)) {
      const fresh = (await api('csrf-token')).csrf_token
      if (fresh) return api(path, method, data, fresh)
    }
    if (!response.ok || !body) throw new Error(body?.error || 'Host request failed (HTTP ' + response.status + ').')
    if (body.status === false) {
      if (path === 'pin' && method === 'POST') throw new Error('Pairing failed. Request a new PIN in Moonlight.')
      throw new Error(body.error || 'The host could not complete this change. Refresh and try again.')
    }
    return body
  } catch (error) {
    if (error.name === 'AbortError') throw new Error('The host timed out. Check its status before trying again.')
    if (error instanceof TypeError) throw new Error('Could not reach the host. Check that Sunshine is running.')
    throw error
  } finally {
    clearTimeout(timer)
  }
}

/** @brief Preserve unrelated settings, reject stale edits and confirm the write on disk. */
export async function saveSettings(initial, changes) {
  const fresh = await api('config')
  if (!equalOptions(initial, fresh)) throw new Error('Settings changed in another window. Reload before saving.')
  const next = { ...writable(fresh), ...changes }
  for (const [key, value] of Object.entries(next)) {
    if (value === '' || value == null) delete next[key]
  }
  await api('config', 'POST', next)
  const after = await api('config')
  if (!equalOptions(next, after)) throw new Error('The saved settings did not match. Review Advanced settings before restarting.')
  return after
}

/** @brief Validate the current list because Sunshine uses sorted array indexes for deletion. */
export async function removeApp(snapshot, index) {
  const { apps } = await api('apps')
  if (!apps?.[index] || JSON.stringify(snapshot) !== JSON.stringify(apps))
    throw new Error('The library changed. Refresh and try again.')
  return api('apps/' + index, 'DELETE')
}
