// Tipos de la API (espejo de los DTO del backend, en camelCase).

export type Rol = 'admin' | 'usuario'

export type UserInfo = { email: string; nombre: string | null; rol: Rol }

export type Session = { usuario: UserInfo; usuarioReal: UserInfo | null; impersonando: boolean }

export type LoginResponse = { accessToken: string; expiresAt: string; sesion: Session }

export type TablePage<T> = { total: number; filtered: number; offset: number; items: T[] }

export type UsuarioRow = { email: string; nombre: string | null; rol: string }

export type TipoProyecto = 'General' | 'Personal'

export type MiProyectoRow = {
  id: number
  codigo: string | null
  nombre: string
  cliente: string | null
  fase: string | null
  descripcion: string | null
  tipo: TipoProyecto
  fechaDesde: string | null
  fechaHasta: string | null
  horas: number
  editable: boolean
  eliminable: boolean
}

export type ReglasImputacion = { maxHorasDia: number; permitirFinDeSemana: boolean }
