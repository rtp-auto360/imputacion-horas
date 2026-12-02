/** Tipos de presupuesto de los proyectos generales (espejo de TiposPresupuesto en el backend). */
export const TIPOS_PRESUPUESTO = [
  { codigo: 'C', descripcion: 'Presupuesto cerrado' },
  { codigo: 'A', descripcion: 'Presupuesto anual' },
  { codigo: 'S', descripcion: 'Presupuesto semanal' },
  { codigo: 'M', descripcion: 'Presupuesto mensual' },
] as const

export type TipoPresupuesto = (typeof TIPOS_PRESUPUESTO)[number]['codigo']

export const TIPO_PRESUPUESTO_DEFECTO: TipoPresupuesto = 'C'

export const descripcionTipoPresupuesto = (codigo: string | null | undefined) =>
  TIPOS_PRESUPUESTO.find((t) => t.codigo === codigo)?.descripcion ?? ''
