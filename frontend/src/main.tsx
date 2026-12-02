import '@fontsource-variable/inter'
import { broadcastResponseToMainFrame } from '@azure/msal-browser/redirect-bridge'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import App from './App'
import './index.css'

function render() {
  createRoot(document.getElementById('root')!).render(
    <StrictMode>
      <App />
    </StrictMode>,
  )
}

/**
 * MSAL 5: la página de retorno (redirectUri = origen de la app) se carga también dentro de la ventana
 * emergente del login y de los iframes silenciosos. Ahí no debe arrancar la aplicación (pediría tokens y
 * MSAL lanzaría block_nested_popups): solo hay que reenviar la respuesta a la ventana principal.
 */
const url = window.location.hash + window.location.search
const esRespuestaMsal = /[#&?]state=/.test(url) && /[#&?](code|error)=/.test(url)

if (esRespuestaMsal) {
  broadcastResponseToMainFrame().catch((error: unknown) => {
    console.warn('Respuesta de Microsoft no reconocida; se carga la aplicación.', error)
    document.title = 'Horas por proyecto' // el bridge lo cambia a "Microsoft Authentication"
    render()
  })
} else {
  render()
}
