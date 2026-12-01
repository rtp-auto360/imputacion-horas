import { Search, UserCog } from 'lucide-react'
import { useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api } from '../api/client'
import type { TablePage, UsuarioRow } from '../api/types'
import { useAuth } from '../auth/AuthContext'
import { Modal } from './Modal'
import { useToast } from './Toast'

/** Selector de usuario para "Ver como…" (impersonación, solo admins). */
export function ImpersonateModal({ onClose }: { onClose: () => void }) {
  const { session, impersonate } = useAuth()
  const toast = useToast()
  const navigate = useNavigate()
  const [users, setUsers] = useState<UsuarioRow[] | null>(null)
  const [query, setQuery] = useState('')

  useEffect(() => {
    api.get<TablePage<UsuarioRow>>('/api/usuarios', { sort: 'nombre', limit: 500 })
      .then((page) => setUsers(page.items.filter((u) => u.email !== session?.usuario.email)))
      .catch((e) => { toast.error(e); onClose() })
  }, [onClose, session, toast])

  const filtered = useMemo(() => {
    const q = normalize(query)
    return (users ?? []).filter((u) => normalize(`${u.nombre ?? ''} ${u.email}`).includes(q))
  }, [query, users])

  async function choose(email: string) {
    try {
      await impersonate(email)
      onClose()
      navigate('/')
    } catch (e) {
      toast.error(e)
    }
  }

  return (
    <Modal title="Ver la aplicación como…" onClose={onClose} size="sm">
      <div className="input-icon">
        <Search size={16} />
        <input className="input" autoFocus placeholder="Buscar usuario" value={query} onChange={(e) => setQuery(e.target.value)} />
      </div>
      <ul className="pick-list">
        {users === null && <li className="muted">Cargando…</li>}
        {users !== null && filtered.length === 0 && <li className="muted">Sin resultados</li>}
        {filtered.map((u) => (
          <li key={u.email}>
            <button onClick={() => choose(u.email)}>
              <UserCog size={16} />
              <span className="pick-main">{u.nombre ?? u.email}</span>
              <span className="pick-sub">{u.email} · {u.rol}</span>
            </button>
          </li>
        ))}
      </ul>
    </Modal>
  )
}

function normalize(s: string) {
  return s.toLowerCase().normalize('NFD').replace(/[̀-ͯ]/g, '')
}
