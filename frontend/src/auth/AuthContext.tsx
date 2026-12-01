import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, ApiError, impersonationStore, setUnauthorizedHandler, tokenStore } from '../api/client'
import type { LoginResponse, Session } from '../api/types'
import { acquireIdTokenSilent, loginPopup, logoutPopup } from './msal'

type AuthContextValue = {
  /** Sesión efectiva (si un admin impersona, la del usuario impersonado). */
  session: Session | null
  ready: boolean
  /** Mensaje del último intento de acceso fallido (p.ej. sin rol en la Intranet). */
  error: string | null
  /** Admin real, aunque esté impersonando. */
  isRealAdmin: boolean
  /** Rol efectivo admin (falso mientras se impersona a un usuario). */
  isAdmin: boolean
  devLoginEnabled: boolean
  loginWithMicrosoft: () => Promise<void>
  devLogin: (email: string) => Promise<void>
  logout: () => Promise<void>
  impersonate: (email: string | null) => Promise<void>
}

const AuthContext = createContext<AuthContextValue | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [session, setSession] = useState<Session | null>(null)
  const [ready, setReady] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [devLoginEnabled, setDevLoginEnabled] = useState(false)

  const clear = useCallback(() => {
    tokenStore.set(null)
    impersonationStore.set(null)
    setSession(null)
  }, [])

  const loadMe = useCallback(async () => {
    try {
      setSession(await api.get<Session>('/api/auth/me'))
    } catch (e) {
      // Si falla por la impersonación (p.ej. el usuario perdió el rol), se vuelve a la sesión propia.
      if (impersonationStore.get() && e instanceof ApiError && e.status !== 401) {
        impersonationStore.set(null)
        setSession(await api.get<Session>('/api/auth/me'))
        return
      }
      throw e
    }
  }, [])

  const exchange = useCallback(async (response: LoginResponse) => {
    tokenStore.set(response.accessToken)
    impersonationStore.set(null)
    setSession(response.sesion)
    setError(null)
  }, [])

  useEffect(() => {
    setUnauthorizedHandler(clear)
    let cancelled = false

    async function restore() {
      api.get('/api/auth/dev-login').then(() => !cancelled && setDevLoginEnabled(true)).catch(() => {})

      if (tokenStore.get()) {
        try {
          await loadMe()
          if (!cancelled) setReady(true)
          return
        } catch (e) {
          clear()
          if (e instanceof ApiError && e.status === 403) setError(e.message)
        }
      }

      // Sin token propio: intento silencioso con la cuenta de Microsoft ya conocida.
      try {
        const silent = await acquireIdTokenSilent()
        if (!cancelled && silent?.idToken) {
          await exchange(await api.post<LoginResponse>('/api/auth/login', { idToken: silent.idToken }))
        }
      } catch (e) {
        if (e instanceof ApiError) setError(e.message)
      }
      if (!cancelled) setReady(true)
    }

    void restore()
    return () => {
      cancelled = true
      setUnauthorizedHandler(null)
    }
  }, [clear, exchange, loadMe])

  const value = useMemo<AuthContextValue>(() => {
    const real = session?.usuarioReal ?? session?.usuario
    return {
      session,
      ready,
      error,
      isRealAdmin: real?.rol === 'admin',
      isAdmin: session?.usuario.rol === 'admin',
      devLoginEnabled,
      loginWithMicrosoft: async () => {
        setError(null)
        try {
          const result = await loginPopup()
          await exchange(await api.post<LoginResponse>('/api/auth/login', { idToken: result.idToken }))
        } catch (e) {
          setError(e instanceof Error ? e.message : 'No se pudo iniciar sesión.')
        }
      },
      devLogin: async (email: string) => {
        setError(null)
        try {
          await exchange(await api.post<LoginResponse>('/api/auth/dev-login', { email }))
        } catch (e) {
          setError(e instanceof Error ? e.message : 'No se pudo iniciar sesión.')
        }
      },
      logout: async () => {
        clear()
        try {
          await logoutPopup()
        } catch {
          /* la sesión de la app ya está cerrada */
        }
      },
      impersonate: async (email: string | null) => {
        impersonationStore.set(email)
        try {
          await loadMe()
        } catch (e) {
          impersonationStore.set(null)
          await loadMe()
          throw e
        }
      },
    }
  }, [clear, devLoginEnabled, error, exchange, loadMe, ready, session])

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth() {
  const context = useContext(AuthContext)
  if (!context) throw new Error('useAuth debe usarse dentro de AuthProvider.')
  return context
}
