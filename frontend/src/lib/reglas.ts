import { useEffect, useState } from 'react'
import { api } from '../api/client'
import type { ReglasImputacion } from '../api/types'
import { formatDate, isWeekend, today, type IsoDate } from './dates'

let cache: Promise<ReglasImputacion> | null = null

/** Reglas de imputación de la configuración (máx. horas/día, fines de semana). */
export function useReglas(): ReglasImputacion | null {
  const [reglas, setReglas] = useState<ReglasImputacion | null>(null)
  useEffect(() => {
    cache ??= api.get<ReglasImputacion>('/api/configuracion/reglas').catch((e) => {
      cache = null
      throw e
    })
    cache.then(setReglas).catch(() => setReglas({ maxHorasDia: 8, permitirFinDeSemana: false }))
  }, [])
  return reglas
}

/** Tras guardar la configuración, para que el resto de pantallas relean las reglas. */
export function invalidateReglas() {
  cache = null
}

type ProyectoRango = { tipo: string; fechaDesde: string | null; fechaHasta: string | null }

/**
 * Motivo por el que no se puede imputar ese día en ese proyecto, o null si se puede.
 * Es la misma validación que hace el backend (que es quien manda).
 */
export function motivoBloqueo(fecha: IsoDate, proyecto: ProyectoRango | null, reglas: ReglasImputacion | null): string | null {
  if (fecha > today()) return 'Fecha futura'
  if (reglas && !reglas.permitirFinDeSemana && isWeekend(fecha)) return 'Fin de semana'
  if (proyecto?.tipo === 'General') {
    if (proyecto.fechaDesde && fecha < proyecto.fechaDesde) return `Válido desde ${formatDate(proyecto.fechaDesde)}`
    if (proyecto.fechaHasta && fecha > proyecto.fechaHasta) return `Válido hasta ${formatDate(proyecto.fechaHasta)}`
  }
  return null
}

export function rangoTexto(p: ProyectoRango): string | null {
  if (p.tipo !== 'General' || !p.fechaDesde) return null
  return p.fechaHasta ? `${formatDate(p.fechaDesde)} – ${formatDate(p.fechaHasta)}` : `desde ${formatDate(p.fechaDesde)}`
}
