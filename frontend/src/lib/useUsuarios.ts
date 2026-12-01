import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { ProyectoAdminRow, TablePage, UsuarioRow } from '../api/types'

/** Usuarios con acceso a la aplicación (solo admin). */
export function useUsuarios(): UsuarioRow[] | null {
  const [users, setUsers] = useState<UsuarioRow[] | null>(null)
  useEffect(() => {
    let cancelled = false
    api.get<TablePage<UsuarioRow>>('/api/usuarios', { sort: 'nombre', limit: 500 })
      .then((p) => !cancelled && setUsers(p.items))
      .catch(() => !cancelled && setUsers([]))
    return () => { cancelled = true }
  }, [])
  return users
}

/** Proyectos generales (solo admin). refreshKey fuerza la recarga. */
export function useGenerales(refreshKey?: unknown): ProyectoAdminRow[] | null {
  const [list, setList] = useState<ProyectoAdminRow[] | null>(null)
  useEffect(() => {
    let cancelled = false
    api.get<TablePage<ProyectoAdminRow>>('/api/admin/proyectos/generales', { sort: 'nombre', limit: 500 })
      .then((p) => !cancelled && setList(p.items))
      .catch(() => !cancelled && setList([]))
    return () => { cancelled = true }
  }, [refreshKey])
  return list
}

export const nombreUsuario = (u: { nombre: string | null; email: string }) => u.nombre ?? u.email
