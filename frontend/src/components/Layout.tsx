import {
  BarChart3, CalendarDays, ClipboardList, FileBarChart, FolderCog, FolderKanban, FolderSearch, LogOut, Menu, Settings, Undo2, UserCog, Users, X,
} from 'lucide-react'
import { useState, type ReactNode } from 'react'
import { NavLink, Outlet } from 'react-router-dom'
import { useAuth } from '../auth/AuthContext'
import { ImpersonateModal } from './ImpersonateModal'
import { useToast } from './Toast'

type NavItem = { to: string; label: string; icon: ReactNode; end?: boolean }

const userNav: NavItem[] = [
  { to: '/', label: 'Mis horas', icon: <CalendarDays size={18} />, end: true },
  { to: '/resumen', label: 'Resumen anual', icon: <BarChart3 size={18} /> },
  { to: '/resumen-proyectos', label: 'Resumen proyectos', icon: <FolderSearch size={18} /> },
  { to: '/proyectos', label: 'Mis proyectos', icon: <FolderKanban size={18} /> },
]

const adminNav: NavItem[] = [
  { to: '/admin/proyectos', label: 'Gestión de proyectos', icon: <FolderCog size={18} /> },
  { to: '/admin/asignaciones', label: 'Asignaciones', icon: <Users size={18} /> },
  { to: '/admin/imputaciones', label: 'Imputaciones de usuarios', icon: <ClipboardList size={18} /> },
  { to: '/admin/informes', label: 'Informes', icon: <FileBarChart size={18} /> },
  { to: '/admin/configuracion', label: 'Configuración', icon: <Settings size={18} /> },
]

export function Layout() {
  const { session, isAdmin, isRealAdmin, logout, impersonate } = useAuth()
  const toast = useToast()
  const [menuOpen, setMenuOpen] = useState(false)
  const [choosingUser, setChoosingUser] = useState(false)
  if (!session) return null

  const user = session.usuario
  const real = session.usuarioReal ?? user
  const link = (item: NavItem) => (
    <NavLink key={item.to} to={item.to} end={item.end} className="nav-item" onClick={() => setMenuOpen(false)}>
      {item.icon} {item.label}
    </NavLink>
  )

  async function stopImpersonating() {
    try {
      await impersonate(null)
    } catch (e) {
      toast.error(e)
    }
  }

  return (
    <div className={`shell${menuOpen ? ' menu-open' : ''}`}>
      <aside className="sidebar">
        <div className="sidebar-top">
          <img src="/berocam_logo.svg" alt="Berocam" className="logo" />
          <button className="btn-icon sidebar-close" onClick={() => setMenuOpen(false)} aria-label="Cerrar menú"><X size={18} /></button>
        </div>
        <span className="app-name">Horas por proyecto</span>

        <nav className="nav">{userNav.map(link)}</nav>

        {isAdmin && (
          <nav className="nav">
            <span className="nav-section">Administración</span>
            {adminNav.map(link)}
          </nav>
        )}

        <div className="sidebar-footer">
          {isRealAdmin && !session.impersonando && (
            <button className="btn btn-ghost btn-block" onClick={() => setChoosingUser(true)}>
              <UserCog size={18} /> Ver como…
            </button>
          )}
          <div className="user-card">
            <div className="avatar">{(real.nombre ?? real.email).charAt(0).toUpperCase()}</div>
            <div className="user-text">
              <span className="user-name">{real.nombre ?? real.email}</span>
              <span className="user-role">{real.rol === 'admin' ? 'Administrador' : 'Usuario'}</span>
            </div>
            <button className="btn-icon" onClick={() => void logout()} title="Cerrar sesión" aria-label="Cerrar sesión">
              <LogOut size={18} />
            </button>
          </div>
        </div>
      </aside>

      <div className="main">
        <div className="mobile-bar">
          <button className="btn-icon" onClick={() => setMenuOpen(true)} aria-label="Abrir menú"><Menu size={20} /></button>
          <img src="/berocam_logo.svg" alt="Berocam" className="logo-sm" />
        </div>
        {session.impersonando && (
          <div className="impersonation-banner">
            <UserCog size={18} />
            <span>Estás viendo la aplicación como <strong>{user.nombre ?? user.email}</strong>. Lo que hagas quedará registrado a tu nombre.</span>
            <button className="btn btn-secondary btn-sm" onClick={stopImpersonating}><Undo2 size={16} /> Volver a mi usuario</button>
          </div>
        )}
        <Outlet />
      </div>

      {choosingUser && <ImpersonateModal onClose={() => setChoosingUser(false)} />}
    </div>
  )
}

/** Cabecera beige de cada página: título y acciones. */
export function PageHeader({ title, subtitle, children }: { title: string; subtitle?: ReactNode; children?: ReactNode }) {
  return (
    <header className="page-header">
      <div className="page-title">
        <h1>{title}</h1>
        {subtitle && <p className="muted">{subtitle}</p>}
      </div>
      {children && <div className="page-actions">{children}</div>}
    </header>
  )
}

export function PageBody({ children }: { children: ReactNode }) {
  return <section className="page-body">{children}</section>
}
