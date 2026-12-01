import { Check, Lock, X } from 'lucide-react'
import { useMemo, useState } from 'react'
import { api } from '../../api/client'
import type { ProyectoPeriodo, ReglasImputacion } from '../../api/types'
import { daysBetween, formatDate, formatWeekday, isWeekend, type IsoDate } from '../../lib/dates'
import { formatHours } from '../../lib/format'
import { motivoBloqueo } from '../../lib/reglas'
import { HoursInput } from '../HoursInput'
import { Modal } from '../Modal'
import type { Period } from '../PeriodNav'
import { useToast } from '../Toast'
import { ContextPanel } from './ContextPanel'
import { proyectoSubtitulo, proyectoTitulo } from './proyectoLabel'

type Props = {
  proyecto: ProyectoPeriodo
  period: Period
  reglas: ReglasImputacion
  /** Horas por día de TODOS los proyectos en el periodo (incluye este). */
  totalesDia: Record<IsoDate, number>
  onClose: () => void
  onSaved: () => void
}

/**
 * Modificar las horas de un proyecto en el periodo visible: rejilla de 7 días (semana)
 * o lista de días (mes). Solo se envían los días cambiados.
 */
export function EditHorasModal({ proyecto, period, reglas, totalesDia, onClose, onSaved }: Props) {
  const toast = useToast()
  const dias = useMemo(() => daysBetween(period.desde, period.hasta), [period])
  const originales = useMemo(() => {
    const map: Record<IsoDate, { horas: number; horasImputadas: number; rectificada: boolean }> = {}
    for (const d of proyecto.dias) map[d.fecha] = d
    return map
  }, [proyecto])
  const [valores, setValores] = useState<Record<IsoDate, number | null>>(() =>
    Object.fromEntries(dias.map((d) => [d, originales[d]?.horas ?? null])))
  const [saving, setSaving] = useState(false)

  const filas = dias.map((fecha) => {
    const original = originales[fecha]
    const valor = valores[fecha] ?? null
    const otros = (totalesDia[fecha] ?? 0) - (original?.horas ?? 0)
    const cambiado = (valor ?? 0) !== (original?.horas ?? 0)
    const bloqueo = original?.rectificada ? 'Rectificada por un administrador' : motivoBloqueo(fecha, proyecto, reglas)
    const excede = valor !== null && otros + valor > reglas.maxHorasDia
    // Un día bloqueado se puede dejar como está; solo se impide cambiarlo (salvo borrar uno no rectificado).
    const editable = !bloqueo || (original !== undefined && !original.rectificada)
    return { fecha, original, valor, otros, cambiado, bloqueo, excede, editable }
  })

  const cambios = filas.filter((f) => f.cambiado)
  const errores = cambios.filter((f) => f.excede || (f.bloqueo && f.valor !== null))
  const total = filas.reduce((s, f) => s + (f.valor ?? 0), 0)

  async function save() {
    if (cambios.length === 0) return onClose()
    setSaving(true)
    try {
      await api.put(`/api/imputaciones/proyecto/${proyecto.proyectoId}`, {
        dias: cambios.map((f) => ({ fecha: f.fecha, horas: f.valor })),
      })
      toast.success('Horas guardadas.')
      onSaved()
      onClose()
    } catch (e) {
      toast.error(e)
    } finally {
      setSaving(false)
    }
  }

  const semana = period.mode === 'semana'
  return (
    <Modal
      title={proyectoTitulo(proyecto)}
      size={semana ? 'lg' : 'md'}
      onClose={onClose}
      footer={
        <>
          <span className="footer-total">Total: <strong>{formatHours(total)} h</strong></span>
          <button className="btn btn-secondary" onClick={onClose}><X size={16} /> Cancelar</button>
          <button className="btn btn-primary" onClick={save} disabled={saving || errores.length > 0}>
            <Check size={16} /> Guardar
          </button>
        </>
      }
    >
      {proyectoSubtitulo(proyecto) && <p className="muted modal-sub">{proyectoSubtitulo(proyecto)}</p>}
      <ContextPanel proyectoId={proyecto.proyectoId} />

      <div className={semana ? 'week-grid' : 'day-list'}>
        {filas.map((f) => (
          <div key={f.fecha} className={`day-cell${f.bloqueo ? ' blocked' : ''}${isWeekend(f.fecha) ? ' weekend' : ''}${f.excede ? ' error' : ''}`}>
            <span className="day-label" title={formatDate(f.fecha)}>{semana ? formatWeekday(f.fecha) : `${formatWeekday(f.fecha)} · ${formatDate(f.fecha)}`}</span>
            <div className="day-input">
              {f.original?.rectificada && <Lock size={14} />}
              <HoursInput compact value={f.valor} max={reglas.maxHorasDia} disabled={!f.editable}
                ariaLabel={`Horas del ${formatDate(f.fecha)}`}
                onChange={(v) => setValores((prev) => ({ ...prev, [f.fecha]: v }))} />
            </div>
            <span className="day-hint">
              {f.excede
                ? `Máx. ${formatHours(reglas.maxHorasDia)} h/día (otros: ${formatHours(f.otros)} h)`
                : f.original?.rectificada && f.original.horasImputadas !== f.original.horas
                  ? `Imputadas: ${formatHours(f.original.horasImputadas)} h`
                  : f.bloqueo ?? (f.otros > 0 ? `Otros proyectos: ${formatHours(f.otros)} h` : '')}
            </span>
          </div>
        ))}
      </div>
    </Modal>
  )
}
