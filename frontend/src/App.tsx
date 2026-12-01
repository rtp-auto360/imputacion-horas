import { LoaderCircle } from 'lucide-react'
import type { ReactNode } from 'react'
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom'
import { AuthProvider, useAuth } from './auth/AuthContext'
import { Layout } from './components/Layout'
import { ToastProvider } from './components/Toast'
import LoginPage from './pages/LoginPage'
import MisHorasPage from './pages/MisHorasPage'
import MisProyectosPage from './pages/MisProyectosPage'
import ResumenAnualPage from './pages/ResumenAnualPage'
import Placeholder from './pages/Placeholder'

function RequireAdmin({ children }: { children: ReactNode }) {
  const { isAdmin } = useAuth()
  return isAdmin ? children : <Navigate to="/" replace />
}

function AppRoutes() {
  const { ready, session } = useAuth()

  if (!ready) {
    return <div className="splash"><LoaderCircle size={28} className="spin" /></div>
  }
  if (!session) {
    return <LoginPage />
  }

  return (
    <Routes>
      <Route element={<Layout />}>
        <Route index element={<MisHorasPage />} />
        <Route path="resumen" element={<ResumenAnualPage />} />
        <Route path="proyectos" element={<MisProyectosPage />} />
        <Route path="admin">
          <Route path="proyectos" element={<RequireAdmin><Placeholder title="Gestión de proyectos" fase="fase 5" /></RequireAdmin>} />
          <Route path="asignaciones" element={<RequireAdmin><Placeholder title="Asignaciones" fase="fase 5" /></RequireAdmin>} />
          <Route path="imputaciones" element={<RequireAdmin><Placeholder title="Imputaciones de usuarios" fase="fase 5" /></RequireAdmin>} />
          <Route path="informes" element={<RequireAdmin><Placeholder title="Informes" fase="fase 5" /></RequireAdmin>} />
          <Route path="configuracion" element={<RequireAdmin><Placeholder title="Configuración" fase="fase 5" /></RequireAdmin>} />
        </Route>
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}

export default function App() {
  return (
    <BrowserRouter>
      <ToastProvider>
        <AuthProvider>
          <AppRoutes />
        </AuthProvider>
      </ToastProvider>
    </BrowserRouter>
  )
}
