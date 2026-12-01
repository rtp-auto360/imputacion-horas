import { config } from '../config'

// Sesión guardada en localStorage. La impersonación también se recuerda entre recargas.
const TOKEN_KEY = 'hp.token'
const IMPERSONATE_KEY = 'hp.impersonate'

function safeGet(key: string) {
  try { return localStorage.getItem(key) } catch { return null }
}
function safeSet(key: string, value: string | null) {
  try {
    if (value === null) localStorage.removeItem(key)
    else localStorage.setItem(key, value)
  } catch { /* almacenamiento no disponible */ }
}

export const tokenStore = {
  get: () => safeGet(TOKEN_KEY),
  set: (token: string | null) => safeSet(TOKEN_KEY, token),
}

export const impersonationStore = {
  get: () => safeGet(IMPERSONATE_KEY),
  set: (email: string | null) => safeSet(IMPERSONATE_KEY, email),
}

/** Error de la API con el mensaje en español que devuelve el backend ({ detail }). */
export class ApiError extends Error {
  readonly status: number
  constructor(status: number, message: string) {
    super(message)
    this.status = status
  }
}

let onUnauthorized: (() => void) | null = null
/** El AuthProvider registra aquí qué hacer cuando el token caduca (401). */
export function setUnauthorizedHandler(handler: (() => void) | null) {
  onUnauthorized = handler
}

type Query = Record<string, string | number | boolean | null | undefined>

export function buildUrl(path: string, query?: Query) {
  const params = new URLSearchParams()
  for (const [k, v] of Object.entries(query ?? {})) {
    if (v !== null && v !== undefined && v !== '') params.set(k, String(v))
  }
  const qs = params.toString()
  return `${config.apiBase}${path}${qs ? `?${qs}` : ''}`
}

function headers(json: boolean): Headers {
  const h = new Headers()
  const token = tokenStore.get()
  if (token) h.set('Authorization', `Bearer ${token}`)
  const imp = impersonationStore.get()
  if (imp) h.set('X-Impersonate-User', imp)
  if (json) h.set('Content-Type', 'application/json')
  return h
}

async function raw(method: string, path: string, query?: Query, body?: unknown): Promise<Response> {
  let response: Response
  const isForm = body instanceof FormData
  try {
    response = await fetch(buildUrl(path, query), {
      method,
      headers: headers(body !== undefined && !isForm),
      body: body === undefined ? undefined : isForm ? body : JSON.stringify(body),
    })
  } catch {
    throw new ApiError(0, 'No se puede conectar con el servidor.')
  }

  if (!response.ok) {
    let detail = `Error ${response.status}`
    try {
      const data = await response.json()
      if (data?.detail) detail = data.detail
      else if (data?.title) detail = data.title
    } catch { /* sin cuerpo JSON */ }
    if (response.status === 401) onUnauthorized?.()
    throw new ApiError(response.status, detail)
  }
  return response
}

async function json<T>(method: string, path: string, query?: Query, body?: unknown): Promise<T> {
  const response = await raw(method, path, query, body)
  if (response.status === 204) return undefined as T
  const text = await response.text()
  return (text ? JSON.parse(text) : undefined) as T
}

export const api = {
  get: <T>(path: string, query?: Query) => json<T>('GET', path, query),
  post: <T>(path: string, body?: unknown, query?: Query) => json<T>('POST', path, query, body ?? {}),
  put: <T>(path: string, body?: unknown, query?: Query) => json<T>('PUT', path, query, body ?? {}),
  del: <T>(path: string, query?: Query) => json<T>('DELETE', path, query),

  /** Sube un archivo como multipart/form-data (campo `field`). */
  upload: <T>(path: string, file: File, field: string, query?: Query) => {
    const form = new FormData()
    form.append(field, file)
    return json<T>('POST', path, query, form)
  },

  /** Descarga un archivo (p.ej. export .xlsx) respetando el nombre que propone el servidor. */
  async download(path: string, query: Query, fallbackName: string) {
    const response = await raw('GET', path, query)
    const blob = await response.blob()
    const disposition = response.headers.get('Content-Disposition') ?? ''
    const match = /filename\*=UTF-8''([^;]+)/i.exec(disposition) ?? /filename="?([^";]+)"?/i.exec(disposition)
    const name = match ? decodeURIComponent(match[1]) : fallbackName
    const url = URL.createObjectURL(blob)
    const a = document.createElement('a')
    a.href = url
    a.download = name
    document.body.appendChild(a)
    a.click()
    a.remove()
    URL.revokeObjectURL(url)
  },
}
