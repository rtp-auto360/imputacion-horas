import { CalendarDays, FolderKanban, LogOut, Plus } from 'lucide-react'

// Esqueleto visual de la fase 0. El layout definitivo (menú, rutas, auth) llega en la fase 3.
export default function App() {
  return (
    <div className="shell">
      <aside className="sidebar">
        <img src="/berocam_logo.svg" alt="Berocam" className="logo" />
        <nav>
          <a className="nav-item active"><CalendarDays size={18} /> Mis horas</a>
          <a className="nav-item"><FolderKanban size={18} /> Mis proyectos</a>
        </nav>
        <button className="btn-ghost sidebar-footer"><LogOut size={18} /> Cerrar sesión</button>
      </aside>
      <main className="content">
        <header className="topbar">
          <h1>Horas por proyecto</h1>
          <button className="btn-primary"><Plus size={18} /> Añadir imputación</button>
        </header>
        <section className="body">
          <p className="muted">Proyecto creado. Siguiente paso: autenticación y modelo de datos.</p>
        </section>
      </main>
    </div>
  )
}
