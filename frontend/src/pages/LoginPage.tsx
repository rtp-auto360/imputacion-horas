import { FlaskConical, LogIn } from 'lucide-react'
import { useState } from 'react'
import { useAuth } from '../auth/AuthContext'

export default function LoginPage() {
  const { loginWithMicrosoft, devLogin, devLoginEnabled, error } = useAuth()
  const [busy, setBusy] = useState(false)
  const [devEmail, setDevEmail] = useState('')

  async function run(action: () => Promise<void>) {
    setBusy(true)
    try { await action() } finally { setBusy(false) }
  }

  return (
    <div className="login">
      <div className="login-card">
        <img src="/berocam_logo.svg" alt="Berocam" className="login-logo" />
        <h1>Horas por proyecto</h1>
        <p className="muted">Inicia sesión con tu cuenta de Microsoft de Berocam.</p>
        {error && <div className="alert alert-error">{error}</div>}
        <button className="btn btn-primary btn-block" disabled={busy} onClick={() => run(loginWithMicrosoft)}>
          <LogIn size={18} /> Iniciar sesión con Microsoft
        </button>

        {devLoginEnabled && (
          <form
            className="dev-login"
            onSubmit={(e) => {
              e.preventDefault()
              if (devEmail.trim()) void run(() => devLogin(devEmail.trim()))
            }}
          >
            <span className="dev-login-label"><FlaskConical size={14} /> Solo desarrollo</span>
            <input className="input" type="email" placeholder="email@berocam.es" value={devEmail}
              onChange={(e) => setDevEmail(e.target.value)} />
            <button className="btn btn-secondary" disabled={busy || !devEmail.trim()}>
              <LogIn size={16} /> Entrar como
            </button>
          </form>
        )}
      </div>
    </div>
  )
}
