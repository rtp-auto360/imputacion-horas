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
  /** Del proyecto: presupuesto y saldo (presupuesto − horas de todos los usuarios; 0 sin presupuesto). */
  presupuesto: number
  saldo: number
  /** Periodo del saldo según el tipo de presupuesto ("total", "año 2026", "diciembre 2026", "semana del …"). */
  saldoPeriodo: string | null
  editable: boolean
  eliminable: boolean
}

export type ReglasImputacion = { maxHorasDia: number; permitirFinDeSemana: boolean }

export type ProyectoImputable = {
  id: number
  codigo: string | null
  nombre: string
  cliente: string | null
  fase: string | null
  tipo: TipoProyecto
  fechaDesde: string | null
  fechaHasta: string | null
}

export type DiaImputacion = { id: number; fecha: string; horas: number; horasImputadas: number; rectificada: boolean }

export type ProyectoPeriodo = {
  proyectoId: number
  codigo: string | null
  nombre: string
  cliente: string | null
  fase: string | null
  tipo: TipoProyecto
  fechaDesde: string | null
  fechaHasta: string | null
  horas: number
  horasImputadas: number
  dias: DiaImputacion[]
}

export type ResumenPeriodo = {
  desde: string
  hasta: string
  total: number
  proyectos: ProyectoPeriodo[]
  totalesDia: { fecha: string; horas: number }[]
}

export type Contexto = {
  proyectoId: number
  codigo: string | null
  nombre: string
  tipo: TipoProyecto
  fechaDesde: string | null
  fechaHasta: string | null
  fecha: string
  horasSemana: number
  horasMes: number
  horasTotal: number
  horasDiaProyecto: number
  horasDiaTotal: number
  diaRectificado: boolean
  maxHorasDia: number
  permitirFinDeSemana: boolean
  presupuesto: number
  saldo: number
  saldoPeriodo: string | null
}

export type ResumenAnual = {
  anio: number
  agrupacion: 'mes' | 'semana'
  periodos: { indice: number; etiqueta: string; desde: string; hasta: string }[]
  filas: { proyectoId: number; codigo: string | null; nombre: string; fase: string | null; tipo: TipoProyecto; valores: number[]; total: number; presupuesto: number; saldo: number; saldoPeriodo: string | null }[]
  totales: number[]
  total: number
}

export type ProyectoForm = {
  codigo: string
  nombre: string
  cliente: string
  fase: string
  descripcion: string
  fechaDesde?: string
  fechaHasta?: string
  /** Solo generales: horas presupuestadas como texto del formulario ("120,5"). */
  presupuesto?: string
  /** Solo generales: C, A, S o M. */
  tipoPresupuesto?: string
  /** Solo generales: email del supervisor; '' = sin supervisor. */
  supervisorEmail?: string
}

// ---------- Administración ----------

export type ProyectoAdminRow = {
  id: number
  codigo: string | null
  nombre: string
  cliente: string | null
  fase: string | null
  descripcion: string | null
  tipo: TipoProyecto
  propietarioEmail: string | null
  propietarioNombre: string | null
  fechaDesde: string | null
  fechaHasta: string | null
  presupuesto: number
  /** Solo generales: C, A, S o M. */
  tipoPresupuesto: string | null
  usuarios: number
  horas: number
  saldo: number
  saldoPeriodo: string | null
  creadoEn: string
  /** Solo generales: supervisor (no se muestra como columna, sino como tooltip de la fila). */
  supervisorEmail: string | null
  supervisorNombre: string | null
}

export type ImpactoBorrado = { proyectoId: number; nombre: string; imputaciones: number; horas: number; usuarios: number }

export type AsignacionRow = {
  proyectoId: number
  codigo: string | null
  proyecto: string
  cliente: string | null
  fechaDesde: string | null
  fechaHasta: string | null
  usuarioEmail: string
  usuarioNombre: string | null
  asignadoEn: string
  asignadoPor: string
}

export type ImputacionAdminRow = {
  id: number
  fecha: string
  usuarioEmail: string
  usuarioNombre: string | null
  proyectoId: number
  codigo: string | null
  proyecto: string
  cliente: string | null
  fase: string | null
  tipo: TipoProyecto
  horasImputadas: number
  horasRectificadas: number
  rectificada: boolean
  rectificadoPor: string | null
  rectificadoEn: string | null
}

export type InformeRow = {
  proyectoId: number | null
  codigo: string | null
  proyecto: string | null
  cliente: string | null
  fase: string | null
  tipo: TipoProyecto | null
  usuarioEmail: string | null
  usuarioNombre: string | null
  dias: number
  proyectos: number | null
  usuarios: number | null
  horasImputadas: number
  horas: number
}

export type IntranetDbCheck = { ok: boolean; path: string; mensaje: string; usuarios: number | null; usuariosConRol: number | null }

export type Configuracion = {
  intranetDbPath: string | null
  intranetDbPathRespaldo: string
  maxHorasDia: number
  permitirFinDeSemana: boolean
  estadoIntranet: IntranetDbCheck
}

export type ProyectoImportado = {
  codigo: string
  nombre: string
  fase: string | null
  cliente: string | null
  fechaDesde: string
  fechaHasta: string | null
  accion: 'Crear' | 'Actualizar' | 'SinCambios'
  cambios: string[]
  usuariosNuevos: string[]
  usuariosYaAsignados: string[]
  proyectoId: number | null
}

export type ResultadoImportacion = {
  aplicado: boolean
  filas: number
  filasVacias: number
  filasRepetidas: number
  crear: number
  actualizar: number
  sinCambios: number
  asignacionesNuevas: number
  proyectos: ProyectoImportado[]
  avisos: string[]
  errores: string[]
}

// ---------- Resumen proyectos ----------

export type ProyectoResumible = {
  id: number
  codigo: string | null
  nombre: string
  cliente: string | null
  fase: string | null
  fechaDesde: string | null
  fechaHasta: string | null
  esSupervisor: boolean
}

export type SituacionProyecto = {
  id: number
  codigo: string | null
  nombre: string
  cliente: string | null
  fase: string | null
  fechaDesde: string | null
  fechaHasta: string | null
  supervisorEmail: string | null
  supervisorNombre: string | null
  personas: number
  personasConHoras: number
  horas: number
  presupuesto: number
  tipoPresupuesto: string | null
  saldo: number
  saldoPeriodo: string | null
  veTodasLasPersonas: boolean
}

export type PersonaProyectoRow = {
  email: string
  nombre: string | null
  asignado: boolean
  horas: number
  dias: number
  ultimaImputacion: string | null
}
