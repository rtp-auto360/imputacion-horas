import {
  PublicClientApplication,
  type AuthenticationResult,
} from '@azure/msal-browser'
import { config } from '../config'

const loginRequest = { scopes: config.scopes }

export const msal = new PublicClientApplication({
  auth: {
    clientId: config.clientId,
    authority: `https://login.microsoftonline.com/${config.tenantId}`,
    redirectUri: window.location.origin,
  },
  cache: {
    cacheLocation: 'localStorage',
  },
})

let initPromise: Promise<void> | null = null

export function ensureMsal() {
  if (!initPromise) {
    initPromise = msal.initialize().then(async () => {
      try {
        const result = await msal.handleRedirectPromise()
        if (result?.account) {
          msal.setActiveAccount(result.account)
        }
      } catch (error) {
        console.warn('No se pudo recuperar una respuesta de inicio de sesión pendiente.', error)
      }
    }).catch((error: unknown) => {
      initPromise = null
      throw error
    })
  }
  return initPromise
}

function activeAccount() {
  return msal.getActiveAccount() ?? msal.getAllAccounts()[0] ?? null
}

export async function loginPopup() {
  await ensureMsal()
  const result = await msal.loginPopup(loginRequest)
  if (result.account) {
    msal.setActiveAccount(result.account)
  }
  if (!result.idToken) {
    throw new Error('Microsoft no devolvió un id_token.')
  }
  return result
}

export async function acquireIdTokenSilent() {
  await ensureMsal()
  const account = activeAccount()
  if (!account) return null
  msal.setActiveAccount(account)
  try {
    return await msal.acquireTokenSilent({ ...loginRequest, account })
  } catch (error) {
    console.warn('No se pudo renovar la sesión de Microsoft.', error)
    return null
  }
}

export async function logoutPopup() {
  await ensureMsal()
  const account = activeAccount()
  if (!account) return
  await msal.logoutPopup({
    account,
    postLogoutRedirectUri: window.location.origin,
  })
}

export function microsoftName(result: AuthenticationResult) {
  if (result.account?.name) return result.account.name
  const claims = result.idTokenClaims
  if (!claims || typeof claims !== 'object' || !('name' in claims)) return null
  return typeof claims.name === 'string' ? claims.name : null
}
